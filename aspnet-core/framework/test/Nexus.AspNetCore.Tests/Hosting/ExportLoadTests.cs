using System.Diagnostics;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nexus.AspNetCore.Hosting;
using Nexus.Integration.TestBase.Fixtures;
using Nexus.Integration.TestBase.Observability;
using Nexus.Observability.Export;
using Xunit;
using Xunit.Abstractions;

namespace Nexus.AspNetCore.Tests.Hosting;

// 托管堆快照覆盖整个测试进程，不能并行启动和释放其他宿主。
[CollectionDefinition("Export load", DisableParallelization = true)]
[Collection("Export load")]
public sealed class ExportLoadTests
{
    private const int Clients = 4;
    private const int Rounds = 3;
    private readonly ITestOutputHelper report;

    public ExportLoadTests(ITestOutputHelper report)
    {
        this.report = report;
    }

    [Fact]
    public async Task Requests_survive_interrupted_exports_and_new_data_arrives_after_recoveryAsync()
    {
        var interval = Environment.GetEnvironmentVariable("NEXUS_EXPORT_LOAD_SECONDS");
        var acceptance = interval != null;
        var warmup = acceptance ? 50 : 10;
        var perClient = acceptance ? 150 : 25;
        Assert.True(interval is null or "1" or "15", "NEXUS_EXPORT_LOAD_SECONDS must be 1 or 15");
        var offline = 0;
        await using var receiver = await OtlpReceiver.StartAsync(accept: async context =>
        {
            if (Volatile.Read(ref offline) == 0) return true;
            await context.Request.Body.CopyToAsync(Stream.Null, context.RequestAborted);
            context.Response.StatusCode = 503;
            return false;
        });
        var baseline = await RunAsync(false);
        Assert.Empty(receiver.Requests);
        var enabled = await RunAsync(true);
        var throughputLoss = 100 * (1 - enabled.Rate / baseline.Rate);
        var latencyIncrease = 100 * (enabled.P95 / baseline.P95 - 1);
        report.WriteLine($"Throughput loss={throughputLoss:F2}% P95 increase={latencyIncrease:F2}%");
        // 共享机器上计时会波动。仅在独立验收命令中强制性能目标。
        if (acceptance)
        {
            Assert.True(throughputLoss <= 5 && latencyIncrease <= 10);
        }

        async Task<(double Rate, double P95)> RunAsync(bool enabled)
        {
            await using var fixture = new TestEnvironment();
            receiver.Configure(fixture.Settings, "nexus-load");
            fixture.Settings["Nexus:Observability:Enabled"] = enabled.ToString();
            fixture.Settings["Nexus:Observability:Metrics:ExportIntervalSeconds"] = interval ?? "1";
            var app = await NexusApplication.CreateAsync<NexusAspNetCoreTestsModule>([], fixture.Settings, web =>
                web.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0))
                    .ConfigureLogging(log => log.ClearProviders()));
            app.MapGet("/users/{id}", async () =>
            {
                await Task.Delay(20);
                return "ok";
            });
            await fixture.StartHostAsync(app);
            using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            await BatchAsync(client, warmup);
            var normal = await MeasureAsync(enabled ? "enabled" : "disabled");
            if (!enabled) return (normal.Rate, normal.P95);
            var diagnostics = app.Services.GetRequiredService<ExportDiagnostics>();
            await VerifyExportAsync(normal.Id, 1);
            Assert.Equal(0, diagnostics.Traces.Dropped);
            Assert.Equal(0, diagnostics.Logs.Dropped);

            Volatile.Write(ref offline, 1);
            await receiver.WaitAsync(() => diagnostics.Metrics.Failures > 0, 30);
            await MeasureAsync("offline");
            foreach (var signal in new[] { diagnostics.Traces, diagnostics.Logs, diagnostics.Metrics })
            {
                Assert.True(signal.Dropped > 0);
                Assert.InRange(signal.Pending, 0, 2048);
                report.WriteLine($"{signal.Signal} failures={signal.Failures} dropped={signal.Dropped} pending={signal.Pending}");
            }
            Volatile.Write(ref offline, 0);
            var recovered = await MeasureAsync("recovered");
            await VerifyExportAsync(recovered.Id, 3);
            return (normal.Rate, normal.P95);

            async Task VerifyExportAsync(string id, int phases)
            {
                await receiver.WaitAsync(() =>
                {
                    var expected = Clients * (warmup + phases * Rounds * perClient);
                    if (!receiver.Instruments.Any(metric => metric.Name == "nexus.http.server.requests" &&
                        metric.Sum.Points.Any(point => point.Integer == expected))) return false;
                    var log = receiver.Records.FirstOrDefault(record =>
                        record.Attributes.Any(tag => tag.Key == "CorrelationId" && tag.Value.Text == id));
                    return log != null && receiver.Spans.Any(span => span.TraceId == log.TraceId);
                }, 30);
            }

            async Task<(double Rate, double P95, string Id)> MeasureAsync(string phase)
            {
                var rates = new List<double>();
                var percentiles = new List<double>();
                var heaps = new List<long>();
                var id = "";
                for (var round = 1; round <= Rounds; round++)
                {
                    var start = Stopwatch.GetTimestamp();
                    var results = await BatchAsync(client, perClient);
                    rates.Add(results.Length / Stopwatch.GetElapsedTime(start).TotalSeconds);
                    var rank = (int)Math.Ceiling(0.95 * results.Length);
                    percentiles.Add(results.OrderBy(item => item.Milliseconds).ElementAt(rank - 1).Milliseconds);
                    id = results[^1].Id;
                    heaps.Add(GC.GetTotalMemory(true));
                    report.WriteLine($"{DateTimeOffset.UtcNow:O} {phase} {round} rate={rates[^1]:F3} P95ms={percentiles[^1]:F3} heap={heaps[^1]}");
                }
                if (phase == "offline") Assert.True(heaps.Max() - heaps.Min() < 16 * 1024 * 1024);
                return (rates.Order().ElementAt(Rounds / 2), percentiles.Order().ElementAt(Rounds / 2), id);
            }
        }
    }

    private static async Task<(double Milliseconds, string Id)[]> BatchAsync(HttpClient client, int count)
    {
        var batches = await Task.WhenAll(Enumerable.Range(0, Clients).Select(async _ =>
        {
            var results = new (double, string)[count];
            for (var i = 0; i < count; i++)
            {
                var start = Stopwatch.GetTimestamp();
                using var response = await client.GetAsync("/users/1");
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Equal("ok", await response.Content.ReadAsStringAsync());
                results[i] = (Stopwatch.GetElapsedTime(start).TotalMilliseconds,
                    Assert.Single(response.Headers.GetValues("X-Correlation-Id")));
            }
            return results;
        }));
        return batches.SelectMany(batch => batch).ToArray();
    }
}
