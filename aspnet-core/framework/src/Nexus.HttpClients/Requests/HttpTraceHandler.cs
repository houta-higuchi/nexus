using System.Diagnostics;
using System.Diagnostics.Metrics;
using Nexus.HttpClients.Correlation;

namespace Nexus.HttpClients.Requests;

public sealed class HttpTraceHandler : DelegatingHandler
{
    private static readonly ActivitySource Source = new ActivitySource("Nexus.HttpClients");
    private static readonly Meter Meter = new Meter("Nexus.HttpClients");
    private static readonly Counter<long> Requests = Meter.CreateCounter<long>("nexus.http.client.requests", "{request}");
    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("http.client.request.duration", "s");
    private static readonly string[] ContextHeaders =
        new string[] { "traceparent", "tracestate", "baggage", "Request-Id", "Correlation-Context" };
    private readonly string operation;
    private readonly Func<Uri?> trustedOrigin;
    private readonly Func<TimeSpan>? bufferedTimeout;
    private readonly int maxBufferSize;

    public HttpTraceHandler(string operation, Func<Uri?> trustedOrigin,
        Func<TimeSpan>? bufferedTimeout = null, int maxBufferSize = int.MaxValue)
    {
        this.operation = operation;
        this.trustedOrigin = trustedOrigin;
        this.bufferedTimeout = bufferedTimeout;
        this.maxBufferSize = maxBufferSize;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        SendCoreAsync(request, cancellationToken, synchronous: false);

    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
        SendCoreAsync(request, cancellationToken, synchronous: true).GetAwaiter().GetResult();

    private async Task<HttpResponseMessage> SendCoreAsync(HttpRequestMessage request,
        CancellationToken cancellationToken, bool synchronous)
    {
        var start = Stopwatch.GetTimestamp();
        using var activity = Start(request);
        using var deadline = Deadline(cancellationToken);
        var token = deadline?.Token ?? cancellationToken;
        HttpResponseMessage? response = null;
        try
        {
            response = synchronous
                ? base.Send(request, token)
                : await base.SendAsync(request, token).ConfigureAwait(false);
            if (deadline != null) await response.Content.LoadIntoBufferAsync(maxBufferSize, token).ConfigureAwait(false);
            return Complete(request, start, activity, response);
        }
        catch (OperationCanceledException error) when (deadline?.IsCancellationRequested == true &&
            !cancellationToken.IsCancellationRequested)
        {
            response?.Dispose();
            var timeout = new TaskCanceledException("HTTP timeout", new TimeoutException("HTTP timeout", error), token);
            Failed(request, start, activity, timeout);
            throw timeout;
        }
        catch (Exception error)
        {
            response?.Dispose();
            Failed(request, start, activity, error);
            throw;
        }
    }

    // 仅用于明确要求完整响应的调用。流式客户端与代理保持按响应头返回。
    private CancellationTokenSource? Deadline(CancellationToken caller)
    {
        if (bufferedTimeout == null) return null;
        var timeout = bufferedTimeout();
        var source = CancellationTokenSource.CreateLinkedTokenSource(caller);
        source.CancelAfter(timeout);
        return source;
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

    private HttpResponseMessage Complete(HttpRequestMessage request, long start,
        Activity? activity, HttpResponseMessage response)
    {
        activity?.SetTag("http.response.status_code", (int)response.StatusCode);
        if ((int)response.StatusCode >= 400) activity?.SetStatus(ActivityStatusCode.Error);
        Record(request, start, (int)response.StatusCode >= 400 ? "error" : "success");
        return response;
    }

    private void Failed(HttpRequestMessage request, long start, Activity? activity, Exception error)
    {
        activity?.SetStatus(ActivityStatusCode.Error);
        Record(request, start, error switch
        {
            TimeoutException or { InnerException: TimeoutException } => "timeout",
            OperationCanceledException => "cancelled",
            _ => "error"
        });
    }

    private void Record(HttpRequestMessage request, long start, string result)
    {
        var tags = new TagList
        {
            { "nexus.http.operation", operation },
            { "http.request.method", request.Method.Method },
            { "nexus.http.result", result }
        };
        Requests.Add(1, tags);
        Duration.Record(Stopwatch.GetElapsedTime(start).TotalSeconds, tags);
    }
}
