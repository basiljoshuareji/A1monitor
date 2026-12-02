using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace A1.Monitor.Tests.Support;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// A Serilog sink that keeps the log events in memory, so a test can check what was logged and at
/// which level (FR-LOG-03). The logger it makes accepts every level.
/// </summary>
//////////////////////////////////////////////////////////////////////////
internal sealed class CapturingSink : ILogEventSink
{
    private readonly object _lock = new();
    private readonly List<LogEvent> _events = new();

    /// <summary>The events written so far.</summary>
    public IReadOnlyList<LogEvent> Events
    {
        get
        {
            lock (_lock)
            {
                return _events.ToList();
            }
        }
    }

    /// <summary>Makes a logger that writes every level to a new sink.</summary>
    /// <returns>The logger and its sink.</returns>
    /// <Exceptions>None.</Exceptions>
    public static (ILogger Logger, CapturingSink Sink) Create()
    {
        var sink = new CapturingSink();
        var logger = new LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Sink(sink).CreateLogger();
        return (logger, sink);
    }

    /// <summary>Remembers one event.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="logEvent">The event.</param>
    /// <Exceptions>None.</Exceptions>
    public void Emit(LogEvent logEvent)
    {
        lock (_lock)
        {
            _events.Add(logEvent);
        }
    }

    /// <summary>Finds the events at one level whose text contains a phrase.</summary>
    /// <returns>The matching events.</returns>
    /// <param name="level">The level to look for.</param>
    /// <param name="text">The phrase that the rendered message must contain.</param>
    /// <Exceptions>None.</Exceptions>
    public IReadOnlyList<LogEvent> Find(LogEventLevel level, string text)
    {
        // Serilog writes text values in quotes when it renders a message; the quotes are left out here.
        return Events.Where(e => e.Level == level && e.RenderMessage().Replace("\"", string.Empty).Contains(text, StringComparison.Ordinal)).ToList();
    }
}
