using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Prometheus;

namespace Tutoring.IntegrationTests.Infrastructure;

[Collection(IntegrationTestCollection.Name)]
public sealed class HttpMetricsTests(IntegrationTestFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task RecordsFinalStatusesAndDuration_WithoutRawPathsOrQueryStrings()
    {
        await using var factory = Fixture.WithMetrics().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
                services.AddControllers().AddApplicationPart(typeof(MetricsProbeController).Assembly)));
        using var client = factory.CreateClient();
        var firstId = Guid.NewGuid().ToString();
        var secondId = Guid.NewGuid().ToString();
        var queryValue = Guid.NewGuid().ToString();
        var before = await ReadMetricsAsync();

        using var first = await client.GetAsync($"/api/metrics-probe/{firstId}?privateValue={queryValue}");
        using var second = await client.GetAsync($"/api/metrics-probe/{secondId}");
        using var failure = await client.GetAsync("/api/metrics-probe/failure");
        using var unauthorized = await client.GetAsync("/api/lessons");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(HttpStatusCode.InternalServerError, failure.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

        var after = await ReadMetricsAsync();
        Assert.Equal(2, ReadProbeCount(after, "http_requests_received_total", "200")
            - ReadProbeCount(before, "http_requests_received_total", "200"));
        Assert.Equal(1, ReadProbeCount(after, "http_requests_received_total", "500")
            - ReadProbeCount(before, "http_requests_received_total", "500"));
        Assert.Equal(2, ReadProbeCount(after, "http_request_duration_seconds_count", "200")
            - ReadProbeCount(before, "http_request_duration_seconds_count", "200"));
        Assert.Contains("code=\"401\"", after);
        Assert.DoesNotContain(firstId, after);
        Assert.DoesNotContain(secondId, after);
        Assert.DoesNotContain(queryValue, after);
    }

    [Fact]
    public async Task MetricsAreNotExposedOnThePublicApiListener()
    {
        await using var factory = Fixture.WithMetrics();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/metrics");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static async Task<string> ReadMetricsAsync()
    {
        using var stream = new MemoryStream();
        await Metrics.DefaultRegistry.CollectAndExportAsTextAsync(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static double ReadProbeCount(string metrics, string metricName, string statusCode)
    {
        var total = 0d;
        foreach (var line in metrics.Split('\n'))
        {
            if (line.StartsWith(metricName + "{", StringComparison.Ordinal)
                && line.Contains("controller=\"MetricsProbe\"", StringComparison.Ordinal)
                && line.Contains($"code=\"{statusCode}\"", StringComparison.Ordinal))
            {
                var value = line[(line.LastIndexOf('}') + 1)..].Trim();
                total += double.Parse(value, CultureInfo.InvariantCulture);
            }
        }

        return total;
    }
}

// Test-only endpoints exercise routing and exception handling without changing business data.
[ApiController]
[AllowAnonymous]
[Route("api/metrics-probe")]
public sealed class MetricsProbeController : ControllerBase
{
    [HttpGet("{id:guid}")]
    public IActionResult Get(Guid id) => Ok();

    [HttpGet("failure")]
    public IActionResult Fail() => throw new InvalidOperationException("Metrics test failure.");
}
