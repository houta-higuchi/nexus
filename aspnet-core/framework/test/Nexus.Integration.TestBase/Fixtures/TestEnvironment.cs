using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace Nexus.Integration.TestBase.Fixtures;

public sealed class TestEnvironment : IAsyncDisposable
{
    private readonly Stack<Func<ValueTask>> _cleanup = new Stack<Func<ValueTask>>();
    private readonly ConfigurationManager _settings = new ConfigurationManager();
    private bool _disposed;

    public TestEnvironment()
    {
    }

    public IConfiguration Settings
    {
        get { return _settings; }
    }

    public async Task StartPostgreSqlAsync(
        Func<IConfiguration, Task>? migrate = null, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var database = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();
        _cleanup.Push(database.DisposeAsync);
        await database.StartAsync(cancellationToken);
        Settings["ConnectionStrings:Default"] = database.GetConnectionString();
        if (migrate != null) await migrate(Settings);
    }

    public async Task<RedisContainer> StartRedisAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var redis = new RedisBuilder().WithImage("redis:7-alpine").Build();
        _cleanup.Push(redis.DisposeAsync);
        await redis.StartAsync(cancellationToken);
        Settings["ConnectionStrings:Redis"] = redis.GetConnectionString();
        return redis;
    }

    public async Task StartHostAsync(WebApplication host, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _cleanup.Push(async () =>
        {
            try
            {
                await host.StopAsync();
            }
            finally
            {
                await host.DisposeAsync();
            }
        });
        await host.StartAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        var errors = new List<Exception>();
        while (_cleanup.TryPop(out var release))
        {
            try
            {
                await release();
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
        }
        ((IDisposable)_settings).Dispose();
        if (errors.Count > 0) throw new AggregateException(errors);
    }
}
