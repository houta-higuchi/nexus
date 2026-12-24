using Microsoft.Extensions.Hosting;
using Nexus.Integration.TestBase.Observability;
using Nexus.Observability.Extensions;
using Xunit;

namespace Nexus.Observability.Tests.Export;

[CollectionDefinition("Runtime", DisableParallelization = true)]
[Collection("Runtime")]
public sealed class RuntimeTests
{
    public RuntimeTests()
    {
    }

    [Fact]
    public async Task Console_hosts_report_process_gauges_with_their_own_identityAsync()
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        using var first = CreateHost("nexus-console");
        using var second = CreateHost("nexus-worker");
        await first.StartAsync();
        await second.StartAsync();
        await receiver.WaitAsync(() => receiver.Metrics.Where(group =>
            group.Scopes.SelectMany(s => s.Metrics).Any(m => m.Name == "process.cpu.utilization"))
            .Select(group => group.Resource.Attributes.Single(a => a.Key == "service.name").Value.Text)
            .Distinct().Count() == 2);
        await second.StopAsync();
        await first.StopAsync();

        var instances = receiver.Metrics.GroupBy(group =>
            group.Resource.Attributes.Single(a => a.Key == "service.instance.id").Value.Text).ToArray();
        Assert.Equal(2, instances.Length);
        foreach (var instance in instances)
        {
            Assert.All(instance, group => Assert.Contains(group.Resource.Attributes,
                a => a.Key == "deployment.environment.name" && a.Value.Text == "Staging"));
            Assert.True(Guid.TryParse(instance.Key, out _));
            var service = Assert.Single(instance.Select(group =>
                group.Resource.Attributes.Single(a => a.Key == "service.name").Value.Text).Distinct());
            Assert.Contains(service, new[] { "nexus-console", "nexus-worker" });
            var metrics = instance.SelectMany(group => group.Scopes).SelectMany(scope => scope.Metrics);
            Assert.InRange(Assert.Single(metrics.Last(m => m.Name == "process.cpu.utilization").Gauge.Points).Number, 0, 1);
            Assert.True(Assert.Single(metrics.Last(m => m.Name == "nexus.runtime.gc.collections").Gauge.Points).Integer >= 0);
            foreach (var name in new[] { "process.memory.usage", "nexus.runtime.gc.heap.size",
                         "dotnet.thread_pool.thread.count" })
            {
                var point = Assert.Single(metrics.Last(m => m.Name == name).Gauge.Points);
                Assert.True(point.Integer > 0);
                Assert.Empty(point.Attributes);
            }
        }

        IHost CreateHost(string name)
        {
            var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Staging" });
            receiver.Configure(builder.Configuration, name);
            builder.Services.AddNexusObservability(builder.Configuration);
            return builder.Build();
        }
    }
}
