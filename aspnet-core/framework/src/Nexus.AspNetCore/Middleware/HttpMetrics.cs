using System.Diagnostics;
using System.Diagnostics.Metrics;
using Nexus.Observability.Configuration;

namespace Nexus.AspNetCore.Middleware;

internal static class HttpMetrics
{
    private static readonly Meter Meter = new Meter("Nexus.AspNetCore");
    private static readonly Counter<long> Requests = Meter.CreateCounter<long>("nexus.http.server.requests", "{request}");
    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("http.server.request.duration", "s");

    internal static void Configure(TelemetryPolicy policy)
    {
        double[] seconds = [.005, .01, .025, .05, .1, .25, .5, 1, 2, 5, 10, 30, 60];
        string[] keys = ["http.route", "http.request.method", "nexus.http.result"];
        policy.AllowAttribute("nexus.http.result", value => value is "success" or "error" or "timeout" or
            "unauthorized" or "forbidden" or "validation" or "not_found" or "rate_limited" or
            "cancelled" or "client_error");
        policy.AllowAttribute("nexus.http.operation", value =>
            value is "http.client" or "http.logout" or "http.oidc" or "http.proxy");
        string[] clientKeys = ["nexus.http.operation", "http.request.method", "nexus.http.result"];
        policy.AllowMetric("nexus.http.client.requests", "{request}", clientKeys);
        policy.AllowMetric("http.client.request.duration", "s", clientKeys, seconds);
        policy.AllowMetric(Requests.Name, Requests.Unit!, keys);
        policy.AllowMetric(Duration.Name, Duration.Unit!, keys, seconds);
    }

    internal static void Record(HttpContext context, string? route, TimeSpan elapsed, bool completed)
    {
        var result = context.Response.StatusCode switch
        {
            _ when context.RequestAborted.IsCancellationRequested => "cancelled",
            _ when !completed => "error",
            >= 500 => "error",
            401 => "unauthorized",
            403 => "forbidden",
            400 or 422 => "validation",
            404 => "not_found",
            429 => "rate_limited",
            >= 400 => "client_error",
            _ => "success"
        };
        // 静态文件中间件没有路由模板。路径只参与分类，不作为标签值。
        if (route is "/health" or "/ready" or "/live" or "/healthz" or "/readyz" or "/livez")
            route = "probe";
        else if (route == null)
            route = context.Response.StatusCode < 400 && Path.HasExtension(context.Request.Path.Value)
                ? "static" : "unmatched";
        var tags = new TagList
        {
            { "http.route", route },
            { "http.request.method", context.Request.Method },
            { "nexus.http.result", result }
        };
        Requests.Add(1, tags);
        Duration.Record(elapsed.TotalSeconds, tags);
    }
}
