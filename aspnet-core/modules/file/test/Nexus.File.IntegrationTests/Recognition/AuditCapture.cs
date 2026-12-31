using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Nexus.File.IntegrationTests.Recognition;

internal sealed class AuditCapture : ILoggerProvider, ILogger
{
    public readonly ConcurrentQueue<string> Entries = new ConcurrentQueue<string>();

    public AuditCapture()
    {
    }

    public ILogger CreateLogger(string categoryName) => this;
    public void Dispose() { }
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel level) => true;
    public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error,
        Func<TState, Exception?, string> format) => Entries.Enqueue(format(state, error) + error);
}
