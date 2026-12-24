using System.Diagnostics;
using Nexus.HttpClients.Correlation;

namespace Nexus.HttpClients.Requests;

public sealed class HttpTraceHandler : DelegatingHandler
{
    private static readonly ActivitySource Source = new ActivitySource("Nexus.HttpClients");
    private static readonly string[] ContextHeaders =
        ["traceparent", "tracestate", "baggage", "Request-Id", "Correlation-Context"];
    private readonly string operation;
    private readonly Func<Uri?> trustedOrigin;

    public HttpTraceHandler(string operation, Func<Uri?> trustedOrigin)
    {
        this.operation = operation;
        this.trustedOrigin = trustedOrigin;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var activity = Start(request);
        try
        {
            return Complete(activity, await base.SendAsync(request, cancellationToken));
        }
        catch
        {
            activity?.SetStatus(ActivityStatusCode.Error);
            throw;
        }
    }

    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var activity = Start(request);
        try
        {
            return Complete(activity, base.Send(request, cancellationToken));
        }
        catch
        {
            activity?.SetStatus(ActivityStatusCode.Error);
            throw;
        }
    }

    private Activity? Start(HttpRequestMessage request)
    {
        foreach (var name in ContextHeaders)
        {
            request.Headers.Remove(name);
            request.Content?.Headers.Remove(name);
        }
        var activity = Source.StartActivity(operation, ActivityKind.Client);
        activity?.SetTag("http.request.method", request.Method.Method);
        // 未开启导出时仍保留本地日志之间的追踪关联。
        if (TrustedCorrelation.MatchesOrigin(request, trustedOrigin()) &&
            Activity.Current is { IdFormat: ActivityIdFormat.W3C, Id: { } parent })
            request.Headers.Add("traceparent", parent);
        return activity;
    }

    private static HttpResponseMessage Complete(Activity? activity, HttpResponseMessage response)
    {
        activity?.SetTag("http.response.status_code", (int)response.StatusCode);
        if ((int)response.StatusCode >= 400) activity?.SetStatus(ActivityStatusCode.Error);
        return response;
    }
}
