using Microsoft.Extensions.Diagnostics.HealthChecks;
using Nexus.Redis.Connections;
using StackExchange.Redis;

namespace Nexus.Redis.HealthChecks;

internal sealed class RedisHealthCheck : IHealthCheck
{
    private readonly RedisConnection _connection;

    public RedisHealthCheck(RedisConnection connection)
    {
        _connection = connection;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var connection = await _connection.GetAsync(cancellationToken);
            await connection.GetDatabase().PingAsync().WaitAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (Exception error) when (error.GetBaseException() is RedisException or TimeoutException ||
            error is RedisException or TimeoutException)
        {
            return HealthCheckResult.Unhealthy("Redis unavailable.");
        }
    }
}
