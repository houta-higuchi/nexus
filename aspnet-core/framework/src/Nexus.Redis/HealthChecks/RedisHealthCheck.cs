using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace Nexus.Redis.HealthChecks;

internal sealed class RedisHealthCheck : IHealthCheck
{
    private readonly Func<IConnectionMultiplexer> _connection;

    // Resolve on demand so an initial connection failure is also reported as unhealthy.
    public RedisHealthCheck(Func<IConnectionMultiplexer> connection)
    {
        _connection = connection;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await _connection().GetDatabase().PingAsync().WaitAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (Exception error) when (error.GetBaseException() is RedisException or TimeoutException ||
            error is RedisException or TimeoutException)
        {
            return HealthCheckResult.Unhealthy("Redis unavailable.");
        }
    }
}
