using System.Diagnostics;
using System.Diagnostics.Metrics;
using Nexus.Observability.Configuration;

namespace Nexus.BackgroundWorkers.Scheduling;

internal static class WorkerTelemetry
{
    private const string Operation = "worker.run";
    private const string Name = "nexus.job.name";
    private const string Result = "nexus.job.result";
    private static readonly ActivitySource Source = new ActivitySource("Nexus.BackgroundWorkers");
    private static readonly Meter Meter = new Meter("Nexus.BackgroundWorkers");
    private static readonly Counter<long> Executions = Meter.CreateCounter<long>("nexus.job.executions", "{execution}");
    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("nexus.job.duration", "s");
    private static readonly Gauge<long> LastExecution = Meter.CreateGauge<long>("nexus.job.last_execution", "s");

    internal static void Configure(TelemetryPolicy policy, string job)
    {
        policy.AllowOperation(Operation);
        policy.AllowAttributeValue(Name, job);
        policy.AllowAttribute(Result, value => value is "success" or "failure" or "cancelled");
        policy.AllowMetric(Executions.Name, Executions.Unit!, [Name, Result]);
        policy.AllowMetric(Duration.Name, Duration.Unit!, [Name, Result],
            [0.001, 0.005, 0.01, 0.05, 0.1, 0.25, 0.5, 1, 2, 5, 10, 30, 60, 300, 900, 3600]);
        policy.AllowMetric(LastExecution.Name, LastExecution.Unit!, [Name]);
    }

    internal static Activity? Start(string job) => Source.StartActivity(Operation)?.SetTag(Name, job);

    internal static void Finish(Activity? activity, string job, string result, TimeProvider clock, long start)
    {
        activity?.SetTag(Result, result);
        if (result == "failure") activity?.SetStatus(ActivityStatusCode.Error);
        if (result == "success") activity?.SetStatus(ActivityStatusCode.Ok);
        var tags = new TagList { { Name, job }, { Result, result } };
        Duration.Record(clock.GetElapsedTime(start).TotalSeconds, tags);
        Executions.Add(1, tags);
        LastExecution.Record(clock.GetUtcNow().ToUnixTimeSeconds(), new KeyValuePair<string, object?>(Name, job));
    }
}
