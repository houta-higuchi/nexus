using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Nexus.HttpClients.Correlation;
using Nexus.Observability.Configuration;

namespace Nexus.AspNetCore.Middleware;

internal sealed class RequestLog
{
    internal const string Summary =
        "{Service} {Method} {Route} {StatusCode} in {ElapsedMs}ms CorrelationId={CorrelationId} TraceId={TraceId} SpanId={SpanId} UserId={UserId} TenantId={TenantId}";
    private const string Failure =
        "HTTP {StatusCode} {ErrorCode} {ExceptionType} CorrelationId={CorrelationId} TraceId={TraceId} SpanId={SpanId} {SafeStack}";

    // 只登记路由和程序元数据，不存储每次请求的标识、异常文本或完整调用链。
    private readonly ConcurrentDictionary<string, byte> routes = new ConcurrentDictionary<string, byte>();
    private readonly ConcurrentDictionary<string, byte> types = new ConcurrentDictionary<string, byte>();
    private readonly ConcurrentDictionary<string, byte> methods = new ConcurrentDictionary<string, byte>();

    public RequestLog()
    {
    }

    internal static bool IsMethod(object value) =>
        value is "GET" or "POST" or "PUT" or "PATCH" or "DELETE" or "OPTIONS" or "HEAD" or "TRACE" or "CONNECT";

    internal static bool IsStatus(object value) => value is long code && code is >= 100 and <= 599;

    public void Configure(TelemetryPolicy policy)
    {
        policy.AllowLog(Summary);
        policy.AllowLog(Failure);
        policy.AllowAttribute("CorrelationId", value => TrustedCorrelation.IsValid(value as string));
        policy.AllowAttribute("Method", IsMethod);
        policy.AllowAttribute("StatusCode", IsStatus);
        policy.AllowAttribute("ElapsedMs", value => value is double ms && double.IsFinite(ms) && ms >= 0);
        policy.AllowAttribute("http.route", value => value is "unmatched" or "static" or "probe" ||
            value is string text && routes.ContainsKey(text));
        policy.AllowAttribute("Route", value => value is string text && routes.ContainsKey(text));
        policy.AllowAttribute("ErrorCode", value => value is "InternalError" or "Unavailable");
        policy.AllowAttribute("ExceptionType", value => value is string type && types.ContainsKey(type));
        policy.AllowAttribute("SafeStack", value => value is string stack && stack.Split('\n').All(methods.ContainsKey));
    }

    public string? Route(HttpContext context)
    {
        var template = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        if (template != null) routes.TryAdd(template, 0);
        return template;
    }

    public void WriteFailure(HttpContext context, ILogger logger, string id, Activity activity, Exception? unhandled)
    {
        var status = context.Response.StatusCode;
        var error = unhandled ?? (status >= 500 ? context.Features.Get<IExceptionHandlerFeature>()?.Error : null);
        if (error == null || context.RequestAborted.IsCancellationRequested || !logger.IsEnabled(LogLevel.Error)) return;

        var type = error.GetType().Name;
        types.TryAdd(type, 0);
        var frames = new List<string>();
        foreach (var frame in new StackTrace(error, false).GetFrames().Take(16))
        {
            var method = frame.GetMethod();
            if (method?.DeclaringType is not { } owner || owner.Assembly.IsDynamic) continue;
            var name = $"{owner.Namespace}.{owner.Name}.{method.Name}";
            methods.TryAdd(name, 0);
            frames.Add(name);
        }
        logger.LogError(Failure, status, status == 503 ? "Unavailable" : "InternalError", type,
            id, activity.TraceId, activity.SpanId, string.Join('\n', frames));
    }
}
