using System.Diagnostics;
using Microsoft.AspNetCore.Http.Features;

namespace Nexus.AspNetCore.Middleware;

internal sealed class HttpServerTrace : IDisposable
{
    private static readonly ActivitySource Source = new ActivitySource("Nexus.AspNetCore");
    private readonly HttpContext context;
    private readonly Activity? previous;
    private readonly IHttpActivityFeature? feature;
    private readonly Activity? original;
    private readonly Activity activity;

    public HttpServerTrace(HttpContext context, bool trusted)
    {
        this.context = context;
        previous = Activity.Current;
        feature = context.Features.Get<IHttpActivityFeature>();
        var headers = context.Request.Headers;
        var parent = default(ActivityContext);
        if (trusted && headers["traceparent"] is { Count: 1 } values)
            ActivityContext.TryParse(values[0], null, isRemote: true, out parent);

        headers.Remove("traceparent");
        headers.Remove("tracestate");
        headers.Remove("baggage");
        headers.Remove("Request-Id");
        headers.Remove("Correlation-Context");

        // ASP.NET Core 可能已从外部头建立 Activity。显式隔离，避免默认父上下文回退到它。
        Activity.Current = null;
        activity = Source.StartActivity("http.server", ActivityKind.Server, parent) ?? StartLocal(parent);
        original = feature?.Activity;
        if (feature != null) feature.Activity = activity;
        activity.SetTag("http.request.method", context.Request.Method);
    }

    public Activity Activity { get { return activity; } }

    private static Activity StartLocal(ActivityContext parent)
    {
        var local = new Activity("http.server").SetIdFormat(ActivityIdFormat.W3C);
        if (parent != default)
            local.SetParentId(parent.TraceId, parent.SpanId, parent.TraceFlags);
        return local.Start();
    }

    public void Dispose()
    {
        var status = context.Response.StatusCode;
        activity.SetTag("http.response.status_code", status);
        if (status >= 500) activity.SetStatus(ActivityStatusCode.Error);
        activity.Dispose();
        if (feature != null && original != null) feature.Activity = original;
        Activity.Current = previous;
    }
}
