using System.Diagnostics;
using System.Diagnostics.Metrics;
using StackExchange.Redis;

namespace Nexus.Redis.Diagnostics;

internal static class RedisTelemetry
{
    private static readonly ActivitySource Source = new ActivitySource("Nexus.Redis");
    private static readonly Meter Meter = new Meter("Nexus.Redis");
    private static readonly Histogram<double> Commands = Meter.CreateHistogram<double>("nexus.redis.command.duration", "s");
    private static readonly Histogram<double> Connections = Meter.CreateHistogram<double>("nexus.redis.connection.duration", "s");

    internal static bool IsEnabled() => Source.HasListeners() || Commands.Enabled;

    internal static void Record(string? command, long start, Exception? error = null)
    {
        var elapsed = Stopwatch.GetElapsedTime(start);
        var end = DateTimeOffset.UtcNow;
        var result = error switch
        {
            null => "success",
            RedisConnectionException => "connection_error",
            TimeoutException => command == null ? "connection_error" : "timeout",
            OperationCanceledException => "cancelled",
            _ => "failure"
        };
        var tags = new TagList { { "nexus.redis.result", result } };
        if (command != null) tags.Add("nexus.redis.command", command);
        var histogram = command == null ? Connections : Commands;
        histogram.Record(elapsed.TotalSeconds, tags);
        using var activity = Source.StartActivity(command == null ? "redis.connect" : "redis.command",
            ActivityKind.Client, Activity.Current?.Context ?? default, tags, startTime: end - elapsed);
        activity?.SetEndTime(end.UtcDateTime);
        if (error != null && error is not OperationCanceledException)
            activity?.SetStatus(ActivityStatusCode.Error);
    }
}
