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
            await Task.WhenAll(first.GetStringAsync("/sample"), second.GetStringAsync("/sample"));
            await receiver.WaitAsync(() => receiver.Spans.Count() >= 2 && receiver.Records.Count() >= 2 &&
                receiver.Metrics.Count() >= 2);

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
        Assert.Equal(2, receiver.Spans.Count());
        Assert.Equal(2, receiver.Records.Count());
        foreach (var (name, amount) in new[] { ("nexus-first", 1), ("nexus-second", 2) })
        {
            var span = Assert.Single(receiver.Traces.Where(r => r.Resource.Attributes.Any(a => a.Value.Text == name))
                .SelectMany(r => r.Scopes).SelectMany(s => s.Spans));
            var log = Assert.Single(receiver.Logs.Where(r => r.Resource.Attributes.Any(a => a.Value.Text == name))
                .SelectMany(r => r.Scopes).SelectMany(s => s.Logs));
            Assert.Equal(span.TraceId, log.TraceId);
            Assert.Equal(amount, Assert.Single(log.Attributes).Value.Integer);
            var metric = receiver.Metrics.Where(r => r.Resource.Attributes.Any(a => a.Value.Text == name))
                .SelectMany(r => r.Scopes).SelectMany(s => s.Metrics).Last();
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
