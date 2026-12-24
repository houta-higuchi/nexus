using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Hosting;
using Nexus.Observability.Configuration;

namespace Nexus.Observability.PostgreSql;

// 只在驱动边界观测。EF 查询、ExecuteUpdate 和直接执行的 SQL 均经过此处。
internal sealed class PostgreSqlCommands : IHostedService, IDisposable
{
    private const string CountName = "nexus.postgresql.commands";
    private const string DurationName = "db.client.operation.duration";
    private const string OperationKey = "db.operation.name";
    private const string ResultKey = "nexus.db.result";
    private const string ErrorKey = "nexus.db.error";
    private const string QueryKey = "db.query.text";
    private static readonly Meter Meter = new Meter("Nexus.PostgreSql");
    private static readonly Counter<long> Count = Meter.CreateCounter<long>(CountName, "{command}");
    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>(DurationName, "s");
    private readonly ActivityListener listener;

    public PostgreSqlCommands(TelemetryHost host)
    {
        // 请求完整的命令属性，但不设置 Recorded 标志。追踪采样和指标互不影响。
        listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "Npgsql",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => host.IsCurrent()
                ? ActivitySamplingResult.AllData : ActivitySamplingResult.None,
            ActivityStopped = activity =>
            {
                if (!host.IsCurrent()) return;
                // 两个监听器的回调顺序无关紧要。追踪处理器可能已经清除了不安全的文本。
                var operation = activity.GetTagItem(ResultKey) != null ? activity.DisplayName :
                    activity.GetTagItem(QueryKey) is string sql ? PostgreSqlQuery.Classify(sql) : null;
                if (operation == null) return;
                var tags = Describe(activity, operation);
                Count.Add(1, tags);
                Duration.Record(activity.Duration.TotalSeconds, tags);
            }
        };
    }

    internal static void Configure(TelemetryPolicy policy)
    {
        foreach (var operation in PostgreSqlQuery.Operations) policy.AllowOperation(operation);
        policy.AllowAttribute(OperationKey, value => value is string text && PostgreSqlQuery.Operations.Contains(text));
        policy.AllowAttribute(ResultKey, value => value is "success" or "failure");
        policy.AllowAttribute(ErrorKey, value => value is "data" or "constraint" or "connection" or
            "transaction" or "syntax" or "cancelled" or "timeout" or "other");
        policy.AllowAttribute("db.system.name", value => value is "postgresql");
        policy.AllowAttribute("db.namespace", value => value is string { Length: > 0 and <= 63 } name &&
            name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'));
        policy.AllowAttribute(QueryKey, PostgreSqlQuery.IsTemplate);
        policy.AllowAttribute("db.query.fingerprint", value => value is string { Length: 64 } hex &&
            hex.All(char.IsAsciiHexDigitLower));
        policy.AllowMetric(CountName, "{command}", [OperationKey, ResultKey, ErrorKey]);
        policy.AllowMetric(DurationName, "s", [OperationKey, ResultKey, ErrorKey],
            [0.001, 0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2, 5, 10]);
    }

    private static TagList Describe(Activity activity, string operation)
    {
        var failed = activity.Status == ActivityStatusCode.Error;
        var tags = new TagList { { OperationKey, operation }, { ResultKey, failed ? "failure" : "success" } };
        if (failed) tags.Add(ErrorKey, ErrorCategory(activity));
        return tags;
    }

    private static string ErrorCategory(Activity activity)
    {
        var code = activity.GetTagItem("db.response.status_code") as string ??
            activity.GetTagItem("error.type") as string;
        return code switch
        {
            "57014" or "System.OperationCanceledException" => "cancelled",
            "System.TimeoutException" => "timeout",
            ['0', '8', ..] => "connection",
            ['2', '2', ..] => "data",
            ['2', '3', ..] => "constraint",
            ['4', '0', ..] => "transaction",
            ['4', '2', ..] => "syntax",
            _ => "other"
        };
    }

    internal static bool PrepareSpan(Activity activity)
    {
        if (activity.GetTagItem(QueryKey) is not string sql) return false;
        var query = new PostgreSqlQuery(sql);
        activity.DisplayName = query.Operation;
        activity.SetTag(QueryKey, query.Template);
        activity.SetTag("db.query.fingerprint", query.Fingerprint);
        foreach (var (key, value) in Describe(activity, query.Operation))
            activity.SetTag(key, value);
        return true;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        ActivitySource.AddActivityListener(listener);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        Dispose();
        return Task.CompletedTask;
    }

    public void Dispose() => listener.Dispose();
}
