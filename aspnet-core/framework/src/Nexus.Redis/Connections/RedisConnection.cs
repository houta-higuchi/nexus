using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexus.Redis.Diagnostics;
using Nexus.Redis.Options;
using StackExchange.Redis;

namespace Nexus.Redis.Connections;

public sealed class RedisConnection : IAsyncDisposable
{
    private readonly RedisOptions options;
    private readonly ILogger<RedisConnection> logger;
    private readonly Lock gate = new Lock();
    private Task<IConnectionMultiplexer>? pending;
    private bool disposed;

    public RedisConnection(IOptions<RedisOptions> options, ILogger<RedisConnection> logger)
    {
        this.options = options.Value;
        this.logger = logger;
    }

    public Task<IConnectionMultiplexer> GetAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (pending == null || pending.IsFaulted || pending.IsCanceled)
                pending = ConnectAsync();

            // One caller can abandon the wait without interrupting other users of this host.
            return pending.WaitAsync(cancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        Task<IConnectionMultiplexer>? connection;
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            connection = pending;
        }

        if (connection == null) return;
        IConnectionMultiplexer active;
        try
        {
            active = await connection;
        }
        catch (Exception error) when (error is RedisException or TimeoutException)
        {
            // Failed attempts are already logged and have no connection to release.
            return;
        }
        await active.DisposeAsync();
    }

    private async Task<IConnectionMultiplexer> ConnectAsync()
    {
        var configuration = ConfigurationOptions.Parse(options.ConnectionString!);
        configuration.IncludeDetailInExceptions = false;
        var start = Stopwatch.GetTimestamp();
        try
        {
            var connection = await ConnectionMultiplexer.ConnectAsync(configuration);
            connection.ConnectionFailed += (_, failure) =>
                logger.LogWarning("Redis connection failed ({FailureType})", failure.FailureType);
            connection.ConnectionRestored += (_, _) =>
                logger.LogInformation("Redis connection restored");
            RedisTelemetry.Record(null, start);
            logger.LogInformation("Redis connection established");
            return RedisCommandProxy.Observe(connection);
        }
        catch (Exception error) when (error is RedisException or TimeoutException)
        {
            RedisTelemetry.Record(null, start, error);
            logger.LogWarning("Redis connection could not be established ({FailureType})", error.GetType().Name);
            throw;
        }
    }
}
