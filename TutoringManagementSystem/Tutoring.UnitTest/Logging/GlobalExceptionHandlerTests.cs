using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Events;
using Serilog.Extensions.Logging;
using Tutoring.Api;
using Tutoring.Api.Features.Auth.Exceptions;
using Tutoring.Api.Features.Common.Http;

namespace Tutoring.UnitTest.Logging;

public sealed class GlobalExceptionHandlerTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Exceptions_AreLoggedOnceWithoutSensitiveDetails(bool unexpected)
    {
        const string sensitive = "private-person@example.com";
        var sink = new RecordingLogSink();
        using var logger = new LoggerConfiguration().WriteTo.Sink(sink).CreateLogger();
        using var factory = new SerilogLoggerFactory(logger);
        var problems = new RecordingProblemDetailsService();
        var handler = new GlobalExceptionHandler(problems, factory.CreateLogger<GlobalExceptionHandler>());
        var context = new DefaultHttpContext { TraceIdentifier = "test-trace" };
        Exception exception;
        if (unexpected)
        {
            exception = new InvalidOperationException(sensitive, new Exception("secret-token"));
        }
        else
        {
            exception = new EmailAlreadyTakenException(sensitive);
        }

        Assert.True(await handler.TryHandleAsync(context, exception, CancellationToken.None));

        var entry = Assert.Single(sink.Events);
        Assert.Equal(unexpected ? LogEventLevel.Error : LogEventLevel.Warning, entry.Level);
        Assert.Null(entry.Exception);
        Assert.DoesNotContain(sensitive, sink.GetJson());
        Assert.DoesNotContain("secret-token", sink.GetJson());
        Assert.Contains("test-trace", sink.GetJson());
        Assert.Equal(unexpected ? 500 : 409, context.Response.StatusCode);
        Assert.NotNull(problems.Context);
        Assert.Null(problems.Context.Exception);
        Assert.Equal("test-trace", problems.Context.ProblemDetails.Extensions["traceId"]);
        Assert.DoesNotContain(sensitive, problems.Context.ProblemDetails.Detail!);
        Assert.DoesNotContain("InvalidOperationException", problems.Context.ProblemDetails.Detail!);
    }

    [Fact]
    public void RequestMetadata_StringRepresentation_ContainsOnlyTraceId()
    {
        var metadata = new RequestMetadata("192.0.2.1", "private-agent", "test-trace");
        Assert.Equal("TraceId: test-trace", metadata.ToString());
    }

    private sealed class RecordingProblemDetailsService : IProblemDetailsService
    {
        public ProblemDetailsContext? Context { get; private set; }

        public ValueTask WriteAsync(ProblemDetailsContext context)
        {
            Context = context;
            return ValueTask.CompletedTask;
        }

        public ValueTask<bool> TryWriteAsync(ProblemDetailsContext context)
        {
            Context = context;
            return ValueTask.FromResult(true);
        }
    }
}
