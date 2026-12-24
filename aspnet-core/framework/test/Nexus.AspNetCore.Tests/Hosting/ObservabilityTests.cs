using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nexus.AspNetCore.Hosting;
using Nexus.AspNetCore.Options;
using Nexus.Integration.TestBase.Fixtures;
using Nexus.Integration.TestBase.Observability;
using Nexus.Observability.Extensions;
using Volo.Abp.Modularity;
using Xunit;

namespace Nexus.AspNetCore.Tests.Hosting;

public sealed class ObservabilityTests
{
    public ObservabilityTests()
    {
    }

    [Fact]
    public async Task Ordinary_and_special_hosts_running_together_only_report_their_own_requestsAsync()
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        using var source = new ActivitySource("Nexus.Sample");
        using var meter = new Meter("Nexus.Sample");
        var counter = meter.CreateCounter<long>("nexus.sample.processed");
        await using (var fixture = new TestEnvironment())
        {
            using var first = await StartAsync<NexusAspNetCoreTestsModule>("nexus-first", 1);
            using var second = await StartAsync<SpecialModule>("nexus-second", 2);
            foreach (var client in new[] { first, second })
            {
                client.DefaultRequestHeaders.Add("traceparent", "00-11111111111111111111111111111111-2222222222222222-00");
                client.DefaultRequestHeaders.Add("baggage", "secret=external");
                client.DefaultRequestHeaders.Add("tracestate", "vendor=external");
            }
            await Task.WhenAll(first.GetStringAsync("/sample"), second.GetStringAsync("/sample"));
            await receiver.WaitAsync(() => receiver.Spans.Count() >= 4 &&
                receiver.Records.Count(log => log.Body.Text == "Processed {amount}") >= 2 &&
                receiver.Instruments.Count(metric => metric.Name == "nexus.sample.processed") >= 2);

            async Task<HttpClient> StartAsync<T>(string name, int amount) where T : AbpModule
            {
                receiver.Configure(fixture.Settings, name);
                var app = await NexusApplication.CreateAsync<T>([], fixture.Settings,
                    web => web.UseTestServer().ConfigureServices(services => services.ConfigureNexusTelemetry(policy =>
                    {
                        policy.AllowOperation("sample.process");
                        policy.AllowMetric("nexus.sample.processed", "", []);
                        policy.AllowLog("Processed {amount}");
                        policy.AllowAttribute("amount", value => value is 1L or 2L);
                    })));
                app.MapGet("/sample", () =>
                {
                    using var activity = source.StartActivity("sample.process");
                    counter.Add(amount);
                    app.Logger.LogInformation("Processed {amount}", amount);
                    return "ok";
                });
                await fixture.StartHostAsync(app);
                return app.GetTestClient();
            }
        }
        Assert.Equal(4, receiver.Spans.Count());
        Assert.Equal(2, receiver.Records.Count(log => log.Body.Text == "Processed {amount}"));
        foreach (var (name, amount) in new[] { ("nexus-first", 1), ("nexus-second", 2) })
        {
            var spans = receiver.Traces.Where(r => r.Resource.Attributes.Any(a => a.Value.Text == name))
                .SelectMany(r => r.Scopes).SelectMany(s => s.Spans).ToArray();
            var server = Assert.Single(spans, item => item.Kind == 2);
            Assert.Empty(server.ParentSpanId);
            Assert.NotEqual("11111111111111111111111111111111", Convert.ToHexString(server.TraceId.Span));
            var span = Assert.Single(spans, item => item.Name == "sample.process");
            Assert.Equal(server.TraceId, span.TraceId);
            Assert.Equal(server.SpanId, span.ParentSpanId);
            var log = Assert.Single(receiver.Logs.Where(r => r.Resource.Attributes.Any(a => a.Value.Text == name))
                .SelectMany(r => r.Scopes).SelectMany(s => s.Logs), item => item.Body.Text == "Processed {amount}");
            Assert.Equal(span.TraceId, log.TraceId);
            Assert.Equal(amount, Assert.Single(log.Attributes).Value.Integer);
            var metric = receiver.Metrics.Where(r => r.Resource.Attributes.Any(a => a.Value.Text == name))
                .SelectMany(r => r.Scopes).SelectMany(s => s.Metrics).Last(item => item.Name == "nexus.sample.processed");
            Assert.Equal(amount, Assert.Single(metric.Sum.Points).Integer);
        }
    }

    [DependsOn(typeof(NexusAspNetCoreModule))]
    public sealed class SpecialModule : AbpModule
    {
        public SpecialModule()
        {
        }

        public override void PreConfigureServices(ServiceConfigurationContext context)
        {
            PreConfigure<NexusWebOptions>(web => web.OrdinaryApi = false);
        }
    }
}
