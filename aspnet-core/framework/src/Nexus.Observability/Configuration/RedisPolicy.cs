namespace Nexus.Observability.Configuration;

internal static class RedisPolicy
{
    internal static void Configure(TelemetryPolicy policy, bool tracing)
    {
        if (tracing)
        {
            policy.AllowOperation("redis.command");
            policy.AllowOperation("redis.connect");
        }
        policy.AllowLog("Redis connection established");
        policy.AllowLog("Redis connection could not be established ({FailureType})");
        policy.AllowLog("Redis connection failed ({FailureType})");
        policy.AllowLog("Redis connection restored");
        policy.AllowAttribute("nexus.redis.cache.result", value => value is "hit" or "miss");
        policy.AllowMetric("nexus.redis.cache.lookups", "{lookup}", ["nexus.redis.cache.result"]);
        policy.AllowAttribute("nexus.redis.command", value => value is "GET" or "SET" or "EXPIRE" or "DEL"
            or "TTL" or "SADD" or "SMEMBERS" or "EXISTS" or "PING" or "LOCK_RELEASE");
        policy.AllowAttribute("nexus.redis.result", value => value is "success" or "failure" or "timeout"
            or "connection_error" or "cancelled");
        double[] bounds = [0.0001, 0.0005, 0.001, 0.002, 0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2, 5];
        policy.AllowMetric("nexus.redis.command.duration", "s", ["nexus.redis.command", "nexus.redis.result"], bounds);
        policy.AllowMetric("nexus.redis.connection.duration", "s", ["nexus.redis.result"], bounds);
    }
}
