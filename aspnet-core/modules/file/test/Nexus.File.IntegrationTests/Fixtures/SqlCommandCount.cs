using System.Diagnostics;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace Nexus.File.IntegrationTests.Fixtures;

internal sealed class SqlCommandCount : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
{
    private readonly IDisposable _listener;
    private readonly int _port;
    private IDisposable? _commands;
    private int _count;

    public SqlCommandCount(string connection)
    {
        _port = new NpgsqlConnectionStringBuilder(connection).Port;
        _listener = DiagnosticListener.AllListeners.Subscribe(this);
    }

    public int Count
    {
        get { return Volatile.Read(ref _count); }
    }

    public void OnNext(DiagnosticListener value)
    {
        if (value.Name == "Microsoft.EntityFrameworkCore")
            _commands = value.Subscribe(this, name => name == RelationalEventId.CommandExecuting.Name);
    }

    public void OnNext(KeyValuePair<string, object?> value)
    {
        if (value.Value is CommandEventData { Connection: NpgsqlConnection db } && db.Port == _port)
            Interlocked.Increment(ref _count);
    }

    public void OnCompleted()
    {
    }

    public void OnError(Exception error) => throw error;

    public void Dispose()
    {
        _listener.Dispose();
        _commands?.Dispose();
    }
}
