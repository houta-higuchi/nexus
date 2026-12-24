using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nexus.Observability.Protocol;

namespace Nexus.Integration.TestBase.Observability;

public sealed class OtlpReceiver : IAsyncDisposable
{
    private readonly WebApplication app;
    private readonly bool grpc;
    private readonly ConcurrentQueue<(string Path, byte[] Data)> requests = new ConcurrentQueue<(string, byte[])>();
    private readonly ConcurrentQueue<ResourceSpans> traces = new ConcurrentQueue<ResourceSpans>();
    private readonly ConcurrentQueue<ResourceMetrics> metrics = new ConcurrentQueue<ResourceMetrics>();
    private readonly ConcurrentQueue<ResourceLogs> logs = new ConcurrentQueue<ResourceLogs>();

    private OtlpReceiver(WebApplication app, bool grpc)
    {
        this.app = app;
        this.grpc = grpc;
    }

    public string Endpoint { get { return app.Urls.Single(); } }
    public IEnumerable<(string Path, byte[] Data)> Requests { get { return requests; } }
    public IEnumerable<byte[]> Payloads { get { return requests.Select(request => request.Data); } }
    public IEnumerable<ResourceSpans> Traces { get { return traces; } }
    public IEnumerable<ResourceMetrics> Metrics { get { return metrics; } }
    public IEnumerable<ResourceLogs> Logs { get { return logs; } }
    public IEnumerable<OtlpSpan> Spans { get { return traces.SelectMany(r => r.Scopes).SelectMany(s => s.Spans); } }
    public IEnumerable<OtlpMetric> Instruments { get { return metrics.SelectMany(r => r.Scopes).SelectMany(s => s.Metrics); } }
    public IEnumerable<OtlpLog> Records { get { return logs.SelectMany(r => r.Scopes).SelectMany(s => s.Logs); } }

    public static async Task<OtlpReceiver> StartAsync(bool grpc = false,
        Func<HttpContext, Task<bool>>? accept = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0, listen =>
            listen.Protocols = grpc ? HttpProtocols.Http2 : HttpProtocols.Http1));
        var app = builder.Build();
        var receiver = new OtlpReceiver(app, grpc);
        app.Run(async context =>
        {
            if (accept == null || await accept(context)) await receiver.ReceiveAsync(context);
        });
        await app.StartAsync();
        return receiver;
    }

    public void Configure(IConfiguration configuration, string serviceName)
    {
        var options = configuration.GetSection("Nexus:Observability");
        options["Enabled"] = "true";
        options["ServiceName"] = serviceName;
        options["Otlp:Endpoint"] = Endpoint;
        options["Otlp:Protocol"] = grpc ? "Grpc" : "HttpProtobuf";
        options["Metrics:ExportIntervalSeconds"] = "1";
    }

    public async Task WaitAsync(Func<bool> ready, int seconds = 15)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        while (!ready())
        {
            if (timeout.IsCancellationRequested)
                throw new TimeoutException($"OTLP traces={traces.Count}, logs={logs.Count}, metrics={metrics.Count}");
            await Task.Delay(25);
        }
    }

    private async Task ReceiveAsync(HttpContext context)
    {
        using var stream = new MemoryStream();
        await context.Request.Body.CopyToAsync(stream, context.RequestAborted);
        var data = stream.ToArray();
        requests.Enqueue((context.Request.Path.Value!, data));
        var payload = data.AsSpan(grpc ? 5 : 0);
        switch (context.Request.Path.Value)
        {
            case "/v1/traces" or "/opentelemetry.proto.collector.trace.v1.TraceService/Export":
                foreach (var resource in Nexus.Observability.Protocol.Traces.Parser.ParseFrom(payload).Resources) traces.Enqueue(resource);
                break;
            case "/v1/logs" or "/opentelemetry.proto.collector.logs.v1.LogsService/Export":
                foreach (var resource in Nexus.Observability.Protocol.Logs.Parser.ParseFrom(payload).Resources) logs.Enqueue(resource);
                break;
            case "/v1/metrics" or "/opentelemetry.proto.collector.metrics.v1.MetricsService/Export":
                foreach (var resource in MetricsData.Parser.ParseFrom(payload).Resources) metrics.Enqueue(resource);
                break;
            default:
                context.Response.StatusCode = 404;
                return;
        }
        context.Response.ContentType = grpc ? "application/grpc" : "application/x-protobuf";
        if (grpc)
        {
            context.Response.DeclareTrailer("grpc-status");
            await context.Response.Body.WriteAsync(new byte[5], context.RequestAborted);
            context.Response.AppendTrailer("grpc-status", "0");
        }
    }

    public ValueTask DisposeAsync() => app.DisposeAsync();
}
