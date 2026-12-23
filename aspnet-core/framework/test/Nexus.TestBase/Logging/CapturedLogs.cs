using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Nexus.TestBase.Logging;

public sealed class CapturedLogs : ILoggerProvider, ILogger
{
    private readonly ConcurrentQueue<string> messages = new ConcurrentQueue<string>();
    private readonly ConcurrentQueue<IReadOnlyList<KeyValuePair<string, object?>>> records =
        new ConcurrentQueue<IReadOnlyList<KeyValuePair<string, object?>>>();

    public CapturedLogs()
    {
    }

    public IEnumerable<string> Messages
    {
        get { return messages; }
    }

    public IEnumerable<IReadOnlyList<KeyValuePair<string, object?>>> Records
    {
        get { return records; }
    }

    public ILogger CreateLogger(string categoryName) => this;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull
    {
        messages.Enqueue(state.ToString() ?? string.Empty);
        return null;
    }

    public bool IsEnabled(LogLevel level) => true;

    public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        messages.Enqueue(formatter(state, exception) + exception);
        if (state is IReadOnlyList<KeyValuePair<string, object?>> fields)
            records.Enqueue(fields.ToArray());
    }

    public void Dispose()
    {
    }
}
