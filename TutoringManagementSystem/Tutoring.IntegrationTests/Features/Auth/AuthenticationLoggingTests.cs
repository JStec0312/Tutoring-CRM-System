using System.Net;
using System.Net.Http.Json;
using Serilog.Events;
using Tutoring.IntegrationTests.Infrastructure;
using Tutoring.UnitTest.Logging;

namespace Tutoring.IntegrationTests.Features.Auth;

[Collection(IntegrationTestCollection.Name)]
public sealed class AuthenticationLoggingTests(IntegrationTestFixture fixture) : IntegrationTestBase(fixture)
{
    [Theory]
    [InlineData("student")]
    [InlineData("tutor")]
    public async Task AuthenticationFlows_DoNotLogSensitiveValues(string role)
    {
        const string email = "private-person@example.com";
        const string username = "private-username";
        const string password = "PrivatePassword123!";
        const string agent = "private-user-agent";
        var sink = new RecordingLogSink();
        await using var application = Fixture.WithLogSink(sink);
        using var client = application.CreateClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd(agent);

        using var registration = await client.PostAsJsonAsync($"/api/auth/register/{role}",
            new { Email = email, Username = username, Password = password, Is16OrOlder = true });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        var verificationToken = await GetVerificationTokenAsync(email);

        using var confirmation = await client.GetAsync($"/api/auth/email/confirm?token={Uri.EscapeDataString(verificationToken)}");
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        using var login = await client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var loginJson = await login.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        var accessToken = loginJson.GetProperty("accessToken").GetString()!;

        using var resetRequest = await client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = email });
        Assert.Equal(HttpStatusCode.NoContent, resetRequest.StatusCode);
        var resetEvent = await GetPasswordResetEventAsync(email);
        using var reset = await client.PostAsJsonAsync("/api/auth/password-reset",
            new { Token = resetEvent.ResetToken, NewPassword = "ChangedPassword123!" });
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        var output = sink.GetJson();
        Assert.Contains("Registration succeeded", output);
        Assert.Contains("Email confirmed", output);
        Assert.Contains("Login succeeded", output);
        Assert.Contains("Password reset succeeded", output);
        sink.Events.Clear();
        using var invalidConfirmation = await client.GetAsync($"/api/auth/email/confirm?token={Uri.EscapeDataString(verificationToken)}");
        Assert.Equal(HttpStatusCode.Unauthorized, invalidConfirmation.StatusCode);
        Assert.Single(sink.Events, entry => entry.Level == LogEventLevel.Warning);
        Assert.DoesNotContain(sink.Events, entry => entry.Level == LogEventLevel.Error);

        // Inspect both structured properties and rendered messages, including exceptions.
        output += sink.GetJson();
        foreach (var sensitive in new[] { email, username, password, agent, verificationToken, accessToken, resetEvent.ResetToken })
        {
            Assert.DoesNotContain(sensitive, output);
        }
        Assert.Contains("TraceId", output);
    }
}
