using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Hosting;
using Nexus.AspNetCore;
using Nexus.AspNetCore.Hosting;
using Nexus.Integration.TestBase.Fixtures;
using Nexus.Integration.TestBase.Observability;
using Nexus.Redis.Connections;
using Nexus.Redis.Options;
using StackExchange.Redis;
using Xunit;

namespace Nexus.Redis.Tests.Connections;

[Collection("Redis")]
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
    public async Task Invalid_configuration_stops_startup_without_echoing_credentialsAsync(string? value)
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
    public async Task Host_without_redis_starts_and_serves_requests_without_configurationAsync()
    {
        await using var environment = new TestEnvironment();
        await using var receiver = await OtlpReceiver.StartAsync();
        var builder = CreateBuilder(null);
        receiver.Configure(builder.Configuration, "nexus-without-cache");
        await builder.AddApplicationAsync<NexusAspNetCoreModule>();
        var app = builder.Build();
        await app.InitializeApplicationAsync();
        app.MapGet("/", () => "ready");
        await environment.StartHostAsync(app);
        using var client = app.GetTestClient();
        Assert.Equal("ready", await client.GetStringAsync("/"));
        Assert.Null(app.Services.GetService<RedisConnection>());
    }

    [Fact]
    public async Task One_connection_is_shared_across_scopes_and_disposed_by_the_hostAsync()
    {
        RedisConnection owner;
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
            owner = app.Services.GetRequiredService<RedisConnection>();
            connection = await owner.GetAsync();
            using var scope = app.Services.CreateScope();
            Assert.Same(connection, await scope.ServiceProvider.GetRequiredService<RedisConnection>().GetAsync());
            Assert.Equal(3, connection.GetDatabase().Database);
            Assert.True(await connection.GetDatabase().StringSetAsync("probe", "ok"));
            Assert.False(await connection.GetDatabase(0).KeyExistsAsync("probe"));
            await app.StopAsync();
        }
        await Assert.ThrowsAsync<ObjectDisposedException>(() => owner.GetAsync());
        Assert.False(connection.IsConnected);
    }

    [Fact]
    public async Task Code_can_supply_the_connection_string_without_enabling_probesAsync()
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
    public async Task A_failed_first_connection_can_recover_in_the_same_hostAsync()
    {
        await using var environment = new TestEnvironment();
        var redis = await environment.StartRedisAsync();
        var builder = CreateBuilder(environment.Settings["ConnectionStrings:Redis"] + ",connectRetry=0,connectTimeout=1000");
        builder.Configuration["Nexus:Redis:HealthCheckEnabled"] = "true";
        await builder.AddApplicationAsync<NexusRedisTestsModule>();
        var app = builder.Build();
        await app.InitializeApplicationAsync();
        await environment.StartHostAsync(app);
        var health = app.Services.GetRequiredService<HealthCheckService>();
        var password = Guid.NewGuid().ToString("N");
        var blocked = await redis.ExecAsync(["redis-cli", "CONFIG", "SET", "requirepass", password]);
        Assert.Contains("OK", blocked.Stdout);
        Assert.Equal(HealthStatus.Unhealthy, (await health.CheckHealthAsync()).Status);
        var restored = await redis.ExecAsync(["redis-cli", "-a", password, "CONFIG", "SET", "requirepass", ""]);
        Assert.Contains("OK", restored.Stdout);
        Assert.Equal(HealthStatus.Healthy, (await health.CheckHealthAsync()).Status);
    }

    [Fact]
    public async Task Cancelling_one_cold_probe_does_not_interrupt_the_other_waiterAsync()
    {
        await using var environment = new TestEnvironment();
        var redis = await environment.StartRedisAsync();
        var builder = CreateBuilder(environment.Settings["ConnectionStrings:Redis"] + ",connectTimeout=15000");
        builder.Configuration["Nexus:Redis:HealthCheckEnabled"] = "true";
        await builder.AddApplicationAsync<NexusRedisTestsModule>();
        var app = builder.Build();
        await app.InitializeApplicationAsync();
        await environment.StartHostAsync(app);
        var health = app.Services.GetRequiredService<HealthCheckService>();
        var pause = await redis.ExecAsync(["redis-cli", "CLIENT", "PAUSE", "5000", "ALL"]);
        Assert.Contains("OK", pause.Stdout);
        using var cancellation = new CancellationTokenSource();
        var first = health.CheckHealthAsync(cancellation.Token);
        var second = health.CheckHealthAsync();
        await Task.Delay(250);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.False(second.IsCompleted);
        Assert.Equal(HealthStatus.Healthy, (await second).Status);
    }

    [Fact]
    public async Task Enabled_probe_reports_a_cold_outage_without_exposing_configurationAsync()
    {
        await using var environment = new TestEnvironment();
        environment.Settings["ConnectionStrings:Redis"] = "127.0.0.1:1,connectRetry=0,connectTimeout=500,password=hidden";
        environment.Settings["Nexus:Redis:HealthCheckEnabled"] = "true";
        var app = await NexusApplication.CreateAsync<NexusRedisTestsModule>([], environment.Settings,
            web => web.UseTestServer());
        app.MapHealthChecks("/ready");
        await environment.StartHostAsync(app);
        using var client = app.GetTestClient();
        Assert.Equal("Healthy", await client.GetStringAsync("/health"));
        using var response = await client.GetAsync("/ready");
        Assert.Equal(503, (int)response.StatusCode);
        Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync());
    }

    private static WebApplicationBuilder CreateBuilder(string? connectionString)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Host.UseAutofac();
        builder.Configuration["ConnectionStrings:Redis"] = connectionString;
        return builder;
    }
}
