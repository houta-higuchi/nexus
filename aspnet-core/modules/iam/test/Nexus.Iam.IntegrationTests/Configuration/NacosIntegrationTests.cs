using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Nexus.Iam.HttpApi.Host;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Configuration;

public sealed class NacosIntegrationTests : IClassFixture<NacosFixture>
{
    private readonly NacosFixture _nacos;

    public NacosIntegrationTests(NacosFixture nacos)
    {
        _nacos = nacos;
    }

    [Fact]
    public async Task Remote_retention_applies_to_the_running_api_and_security_history()
    {
        await _nacos.PublishAsync(7);
        await using var api = await CreateApiAsync();
        await api.StartAsync();
        Assert.Equal("7", api.Configuration["Audit:RetentionDays"]);
        Assert.Equal(7, api.Configuration.GetSection("Audit").GetValue<int>("RetentionDays"));
        Assert.Equal(7, api.Services.GetRequiredService<IOptions<AuditOptions>>().Value.RetentionDays);
        await AuditFixture.VerifyRetentionAsync(api, 7);
        await _nacos.VerifyReadOnlyAsync();
        await api.StopAsync();
    }

    [Fact]
    public async Task Only_the_exact_resource_is_used_and_deleting_it_blocks_startup()
    {
        await _nacos.PublishAsync(31, namespaceId: "public");
        await _nacos.PublishAsync(32, group: "DEFAULT_GROUP");
        await _nacos.PublishAsync(33, dataId: "other-api.json");
        await _nacos.PublishAsync(7);
        await using (var api = await CreateApiAsync())
        {
            await api.StartAsync();
            Assert.Equal("7", api.Configuration["Audit:RetentionDays"]);
            await api.StopAsync();
        }

        await _nacos.DeleteAsync();
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await using var unexpected = await CreateApiAsync();
        });
        Assert.Contains("Nacos read", failure.Message);
    }

    [Fact]
    public async Task Published_changes_survive_an_outage_and_apply_on_restart()
    {
        await _nacos.PublishAsync(7);
        await using (var api = await CreateApiAsync())
        {
            await api.StartAsync();
            Assert.Equal("7", api.Configuration["Audit:RetentionDays"]);
            await _nacos.PublishAsync(14);
            await _nacos.WhileOfflineAsync(() =>
                Assert.Equal("7", api.Configuration["Audit:RetentionDays"]));
            await api.StopAsync();
        }
        await using var restarted = await CreateApiAsync();
        await restarted.StartAsync();
        Assert.Equal("14", restarted.Configuration["Audit:RetentionDays"]);
        await restarted.StopAsync();
    }

    private Task<WebApplication> CreateApiAsync() =>
        IamHost.CreateAsync(["--environment=Testing"], _nacos.Settings(), web =>
            web.UseTestServer().ConfigureServices(services =>
                services.AddOptions<AuditOptions>().BindConfiguration("Audit")));

    private sealed class AuditOptions
    {
        private int _retentionDays;

        public AuditOptions()
        {
        }

        public int RetentionDays
        {
            get { return _retentionDays; }
            set { _retentionDays = value; }
        }
    }
}
