using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Nexus.Integration.TestBase.Fixtures;
using Nexus.Redis.Options;
using StackExchange.Redis;
using Volo.Abp.AspNetCore;
using Xunit;

namespace Nexus.Redis.Tests.Connections;

public class RedisTests
{
    public RedisTests()
    {
    }

    [Theory]
    [InlineData(null)]
    [InlineData("password=hidden")]
    [InlineData("localhost,connectTimeout=hidden")]
    [InlineData("localhost,asyncTimeout=0,password=hidden")]
    public async Task Invalid_configuration_stops_startup_without_echoing_credentials(string? value)
    {
        await using var environment = new TestEnvironment();
        var builder = CreateBuilder(value);
        await builder.AddApplicationAsync<NexusRedisTestsModule>();
        var app = builder.Build();
        await app.InitializeApplicationAsync();
        var failure = await Assert.ThrowsAsync<OptionsValidationException>(() => environment.StartHostAsync(app));
        Assert.Contains("ConnectionStrings:Redis", failure.Message);
        Assert.DoesNotContain("hidden", failure.ToString());
    }

    [Fact]
    public async Task Host_without_redis_starts_and_serves_requests_without_configuration()
    {
        await using var environment = new TestEnvironment();
        var builder = CreateBuilder(null);
        await builder.AddApplicationAsync<AbpAspNetCoreModule>();
        var app = builder.Build();
        await app.InitializeApplicationAsync();
        app.MapGet("/", () => "ready");
        await environment.StartHostAsync(app);
        using var client = app.GetTestClient();
        Assert.Equal("ready", await client.GetStringAsync("/"));
        Assert.Null(app.Services.GetService<IConnectionMultiplexer>());
    }

    [Fact]
    public async Task One_connection_is_shared_across_scopes_and_disposed_by_the_host()
    {
        IConnectionMultiplexer connection;
        await using var environment = new TestEnvironment();
        await environment.StartRedisAsync();
        var builder = CreateBuilder(environment.Settings["ConnectionStrings:Redis"] + ",defaultDatabase=3");
        builder.Configuration["Nexus:Redis:HealthCheckEnabled"] = "true";
        await builder.AddApplicationAsync<NexusRedisTestsModule>();
        await using (var app = builder.Build())
        {
            await app.InitializeApplicationAsync();
            app.MapHealthChecks("/ready");
            await app.StartAsync();
            using var client = app.GetTestClient();
            Assert.Equal("Healthy", await client.GetStringAsync("/ready"));
            var report = await app.Services.GetRequiredService<HealthCheckService>().CheckHealthAsync();
            Assert.Equal(HealthStatus.Healthy, report.Entries["redis"].Status);
            connection = app.Services.GetRequiredService<IConnectionMultiplexer>();
            using var scope = app.Services.CreateScope();
            Assert.Same(connection, scope.ServiceProvider.GetRequiredService<IConnectionMultiplexer>());
            Assert.Equal(3, connection.GetDatabase().Database);
            Assert.True(await connection.GetDatabase().StringSetAsync("probe", "ok"));
            Assert.False(await connection.GetDatabase(0).KeyExistsAsync("probe"));
            await app.StopAsync();
        }
        Assert.False(connection.IsConnected);
    }

    [Fact]
    public async Task Code_can_supply_the_connection_string_without_enabling_probes()
    {
        await using var environment = new TestEnvironment();
        var builder = CreateBuilder(null);
        await builder.AddApplicationAsync<NexusRedisTestsModule>();
        builder.Services.AddHealthChecks();
        builder.Services.Configure<RedisOptions>(options => options.ConnectionString = "127.0.0.1:1");
        var app = builder.Build();
        await app.InitializeApplicationAsync();
        await environment.StartHostAsync(app);
        var report = await app.Services.GetRequiredService<HealthCheckService>().CheckHealthAsync();
        Assert.DoesNotContain("redis", report.Entries.Keys);
    }

    [Fact]
    public async Task Enabled_probe_reports_a_cold_outage_without_exposing_configuration()
    {
        await using var environment = new TestEnvironment();
        var builder = CreateBuilder("127.0.0.1:1,connectRetry=0,connectTimeout=500,password=hidden");
        builder.Configuration["Nexus:Redis:HealthCheckEnabled"] = "true";
        await builder.AddApplicationAsync<NexusRedisTestsModule>();
        var app = builder.Build();
        await app.InitializeApplicationAsync();
        app.MapHealthChecks("/ready");
        await environment.StartHostAsync(app);
        using var client = app.GetTestClient();
        using var response = await client.GetAsync("/ready");
        Assert.Equal(503, (int)response.StatusCode);
        Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync());
    }

    private static WebApplicationBuilder CreateBuilder(string? connectionString)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["ConnectionStrings:Redis"] = connectionString;
        return builder;
    }
}
