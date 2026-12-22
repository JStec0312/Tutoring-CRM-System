using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Json;

namespace Tutoring.UnitTest.Logging;

public sealed class RecordingLogSink : ILogEventSink
{
    public ConcurrentQueue<LogEvent> Events { get; } = new();

    public void Emit(LogEvent logEvent) => Events.Enqueue(logEvent);

    public string GetJson()
    {
        using var writer = new StringWriter();
        var formatter = new JsonFormatter();
        foreach (var logEvent in Events)
        {
            formatter.Format(logEvent, writer);
        }
        return writer.ToString();
    }
}
