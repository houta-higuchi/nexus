using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nexus.Integration.TestBase.Observability;
using Nexus.Observability.Export;
using Nexus.Observability.Extensions;
using Xunit;
using Xunit.Abstractions;

namespace Nexus.Observability.Tests.Export;

[Collection("Runtime")]
public sealed class ResilienceTests
{
    private readonly ITestOutputHelper report;

    public ResilienceTests(ITestOutputHelper report)
    {
        this.report = report;
    }

    [Fact]
    public async Task Unreachable_endpoint_preserves_business_and_reports_failed_exports_locallyAsync()
    {
        using var unavailable = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        unavailable.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        await using var app = await StartAsync($"http://{unavailable.LocalEndPoint}");
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        Assert.Equal("ok", await client.GetStringAsync("/process"));
        var traces = app.Services.GetRequiredService<ExportDiagnostics>().Traces;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        while (traces.Failures == 0) await Task.Delay(25, timeout.Token);
        Assert.Equal(1, traces.Dropped);
        Assert.Null(traces.LastSuccess);
        Assert.NotNull(traces.LastFailure);
        Assert.Equal("ok", await client.GetStringAsync("/process"));
    }

    [Fact]
    public async Task Hanging_receiver_does_not_block_business_and_overload_stays_boundedAsync()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = 0;
        await using var receiver = await OtlpReceiver.StartAsync(accept: async context =>
        {
            if (context.Request.Path == "/v1/traces")
            {
                Interlocked.Increment(ref attempts);
                started.TrySetResult();
            }
            await Task.Delay(Timeout.Infinite, context.RequestAborted);
            return false;
        });
        await using var app = await StartAsync(receiver.Endpoint);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        var diagnostics = app.Services.GetRequiredService<ExportDiagnostics>();
        var source = app.Services.GetRequiredService<ActivitySource>();
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Nexus.Sample");
        Assert.Equal("ok", await client.GetStringAsync("/process"));
        await started.Task.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Equal("ok", await client.GetStringAsync("/process"));
        Assert.Equal(0, diagnostics.Traces.Failures);
        var elapsed = Stopwatch.StartNew();
        var memory = new List<long>();
        for (var round = 0; round < 5; round++)
        {
            for (var i = 0; i < 8192; i++)
            {
                using var activity = source.StartActivity("sample.process");
                logger.LogWarning("Sample");
            }
            foreach (var signal in new[] { diagnostics.Traces, diagnostics.Logs })
            {
                Assert.InRange(signal.Pending, 0, 2048);
                Assert.True(signal.Dropped > 0);
            }
            memory.Add(GC.GetTotalMemory(true));
            report.WriteLine($"Round {round + 1}, pending traces={diagnostics.Traces.Pending}, pending logs={diagnostics.Logs.Pending}, heap={memory[^1]}");
        }
        Assert.True(memory.Max() - memory.Min() < 16 * 1024 * 1024, string.Join(", ", memory));
        await receiver.WaitAsync(() => diagnostics.Traces.Failures > 0 && diagnostics.Logs.Failures > 0 &&
            diagnostics.Metrics.Failures > 0, 10);
        var stop = Stopwatch.StartNew();
        await app.StopAsync();
        await app.DisposeAsync();
        Assert.True(stop.Elapsed < TimeSpan.FromSeconds(9), stop.Elapsed.ToString());
        report.WriteLine($"Elapsed {elapsed.Elapsed}, shutdown {stop.Elapsed}, trace attempts={attempts}, dropped traces={diagnostics.Traces.Dropped}, dropped logs={diagnostics.Logs.Dropped}");
        // 接收端始终挂起，除首个已开始的请求外，后续请求必须等待前一批超时。
        Assert.InRange(attempts, 1, 2 + (int)(elapsed.Elapsed.TotalSeconds / 3));
        Assert.Equal(40962, diagnostics.Traces.Dropped);
        Assert.Equal(0, diagnostics.Traces.Pending);
        Assert.True(diagnostics.Logs.Dropped >= 40960);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Rejection_then_recovery_reports_loss_once_without_recursive_exportsAsync(bool grpc)
    {
        var recover = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = 0;
        var propagated = 0;
        await using var receiver = await OtlpReceiver.StartAsync(grpc, async context =>
        {
            if (context.Request.Headers.ContainsKey("traceparent")) Interlocked.Increment(ref propagated);
            if (recover.Task.IsCompleted) return true;
            if (context.Request.Path.Value!.Contains("trace")) Interlocked.Increment(ref attempts);
            if (grpc)
            {
                context.Response.ContentType = "application/grpc";
                context.Response.Headers["grpc-status"] = "14";
            }
            else context.Response.StatusCode = 503;
            await context.Response.CompleteAsync();
            return false;
        });
        using var output = new StringWriter();
        var stderr = Console.Error;
        try
        {
            Console.SetError(output);
            await using var app = await StartAsync(receiver.Endpoint, grpc);
            var diagnostics = app.Services.GetRequiredService<ExportDiagnostics>();
            var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Nexus.Sample");
            using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            Assert.Equal("ok", await client.GetStringAsync("/process"));
            logger.LogWarning("Sample");
            await receiver.WaitAsync(() => diagnostics.Traces.Failures >= 1 && diagnostics.Logs.Failures >= 1 &&
                diagnostics.Metrics.Failures >= 3);
            Assert.Equal(1, attempts);
            Assert.Equal(1, diagnostics.Traces.Dropped);
            Assert.Empty(receiver.Requests);
            recover.SetResult();
            Assert.Equal("ok", await client.GetStringAsync("/process"));
            logger.LogWarning("Sample");
            await receiver.WaitAsync(() => receiver.Spans.Any() && receiver.Records.Any() &&
                diagnostics.Traces.LastSuccess > diagnostics.Traces.LastFailure);
            await receiver.WaitAsync(() => receiver.Instruments.Any(m => m.Name == "nexus.telemetry.last_success" &&
                m.Gauge.Points.Any(p => p.Integer > 0 && p.Attributes.Any(a => a.Value.Text == "traces"))));
            await app.StopAsync();
        }
        finally
        {
            Console.SetError(stderr);
        }

        Assert.Equal(0, propagated);
        Assert.Equal("sample.process", Assert.Single(receiver.Spans).Name);
        Assert.Equal("Sample", Assert.Single(receiver.Records).Body.Text);
        foreach (var name in new[] { "nexus.telemetry.queue.size", "nexus.telemetry.export.failures",
                     "nexus.telemetry.dropped" })
        {
            var metric = receiver.Instruments.Last(m => m.Name == name);
            var points = metric.Sum?.Points ?? metric.Gauge.Points;
            var point = Assert.Single(points, p => p.Attributes.Any(a => a.Key == "signal" && a.Value.Text == "traces"));
            Assert.Equal(name == "nexus.telemetry.queue.size" ? 0 : 1, point.Integer);
        }
        var local = output.ToString().Split('\n').Where(line => line.Contains("service=nexus-resilience"));
        Assert.Single(local, line => line.Contains("signal=traces state=failed") && line.Contains("dropped=1"));
        Assert.Single(local, line => line.Contains("signal=traces state=recovered"));
        Assert.Single(local, line => line.Contains("signal=metrics state=failed"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Partial_acceptance_reports_only_rejected_items_until_full_successAsync(bool grpc)
    {
        var healthy = false;
        await using var receiver = await OtlpReceiver.StartAsync(grpc, async context =>
        {
            if (Volatile.Read(ref healthy)) return true;
            await context.Request.Body.CopyToAsync(Stream.Null, context.RequestAborted);
            // Export*ServiceResponse.partial_success 每种信号均用字段 1 表示拒收条数。
            context.Response.ContentType = grpc ? "application/grpc" : "application/x-protobuf";
            if (grpc)
            {
                context.Response.DeclareTrailer("grpc-status");
                await context.Response.Body.WriteAsync(new byte[] { 0, 0, 0, 0, 4 }, context.RequestAborted);
            }
            await context.Response.Body.WriteAsync(new byte[] { 10, 2, 8, 1 }, context.RequestAborted);
            if (grpc) context.Response.AppendTrailer("grpc-status", "0");
            return false;
        });
        await using var app = await StartAsync(receiver.Endpoint, grpc);
        var diagnostics = app.Services.GetRequiredService<ExportDiagnostics>();
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Nexus.Sample");
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal("ok", await client.GetStringAsync("/process"));
            logger.LogWarning("Sample");
        }
        var signals = new[] { diagnostics.Traces, diagnostics.Logs, diagnostics.Metrics };
        await receiver.WaitAsync(() => signals.All(s => s.LastSuccess != null || s.LastFailure != null));
        Assert.All(signals, signal =>
        {
            Assert.Null(signal.LastSuccess);
            Assert.True(signal.Failures > 0);
            Assert.Equal(signal.Failures, signal.Dropped);
        });
        Volatile.Write(ref healthy, true);
        Assert.Equal("ok", await client.GetStringAsync("/process"));
        logger.LogWarning("Sample");
        await receiver.WaitAsync(() => signals.All(s => s.LastSuccess > s.LastFailure));
        await app.StopAsync();
    }

    private static async Task<WebApplication> StartAsync(string endpoint, bool grpc = false)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, 0));
        builder.Logging.ClearProviders();
        var config = builder.Configuration.GetSection("Nexus:Observability");
        config["Enabled"] = "true";
        config["ServiceName"] = "nexus-resilience";
        config["Otlp:Endpoint"] = endpoint;
        config["Otlp:Protocol"] = grpc ? "Grpc" : "HttpProtobuf";
        config["Metrics:ExportIntervalSeconds"] = "1";
        builder.Services.AddNexusObservability(builder.Configuration);
        builder.Services.ConfigureNexusTelemetry(policy =>
        {
            policy.AllowOperation("sample.process");
            policy.AllowLog("Sample");
        });
        builder.Services.AddSingleton(_ => new ActivitySource("Nexus.Sample"));
        var app = builder.Build();
        var source = app.Services.GetRequiredService<ActivitySource>();
        app.MapGet("/process", () =>
        {
            using var activity = source.StartActivity("sample.process");
            return "ok";
        });
        await app.StartAsync();
        return app;
    }
}
