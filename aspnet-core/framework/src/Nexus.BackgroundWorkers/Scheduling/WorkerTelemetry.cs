using System.Diagnostics;
using System.Diagnostics.Metrics;
using Nexus.Observability.Configuration;

namespace Nexus.BackgroundWorkers.Scheduling;

internal static class WorkerTelemetry
{
    internal const string Summary = "Periodic job {Job} completed with {Result}";
    internal const string Failure = "Periodic job {Job} failed with {ErrorType}";
    private const string Operation = "worker.run";
    private const string Name = "nexus.job.name";
    private const string Result = "nexus.job.result";
    private static readonly ActivitySource Source = new ActivitySource("Nexus.BackgroundWorkers");
    private static readonly Meter Meter = new Meter("Nexus.BackgroundWorkers");
    private static readonly Counter<long> Executions = Meter.CreateCounter<long>("nexus.job.executions", "{execution}");
    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("nexus.job.duration", "s");
    private static readonly Gauge<long> LastExecution = Meter.CreateGauge<long>("nexus.job.last_execution", "s");

    private static readonly Gauge<long> LastResult = Meter.CreateGauge<long>("nexus.job.last_result", "1");

    internal static void Configure(TelemetryPolicy policy, string job)
    {
        policy.AllowOperation(Operation);
        policy.AllowLog(Summary);
        policy.AllowLog(Failure);
        policy.AllowAttributeValue("Job", job);
        policy.AllowAttribute("Result", IsResult);
        policy.AllowAttribute("ErrorType", value => value is string type && type.EndsWith("Exception", StringComparison.Ordinal)
            && type.Length <= 100 && type.All(char.IsAsciiLetterOrDigit));
        policy.AllowMetric(LastResult.Name, LastResult.Unit!, [Name]);
        policy.AllowAttributeValue(Name, job);
        policy.AllowAttribute(Result, IsResult);
        policy.AllowMetric(Executions.Name, Executions.Unit!, [Name, Result]);
        policy.AllowMetric(Duration.Name, Duration.Unit!, [Name, Result],
            [0.001, 0.005, 0.01, 0.05, 0.1, 0.25, 0.5, 1, 2, 5, 10, 30, 60, 300, 900, 3600]);
        policy.AllowMetric(LastExecution.Name, LastExecution.Unit!, [Name]);
    }

    private static bool IsResult(object value) => value is "success" or "failure" or "cancelled";

    internal static Activity? Start(string job) => Source.StartActivity(Operation)?.SetTag(Name, job);

    internal static void Finish(Activity? activity, string job, string result, TimeProvider clock, long start)
    {
        activity?.SetTag(Result, result);
        if (result == "failure") activity?.SetStatus(ActivityStatusCode.Error);
        if (result == "success") activity?.SetStatus(ActivityStatusCode.Ok);
        var tags = new TagList { { Name, job }, { Result, result } };
        Duration.Record(clock.GetElapsedTime(start).TotalSeconds, tags);
        Executions.Add(1, tags);
        var identity = new KeyValuePair<string, object?>(Name, job);
        LastExecution.Record(clock.GetUtcNow().ToUnixTimeSeconds(), identity);
        LastResult.Record(result switch { "success" => 0, "failure" => 1, _ => 2 }, identity);
    }
}
