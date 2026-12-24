using System.Diagnostics;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Nexus.Bff;
using Nexus.Bff.Authentication;
using Nexus.Integration.TestBase.Fixtures;
using Nexus.Integration.TestBase.Observability;
using Nexus.Observability.Configuration;
using Nexus.Observability.Extensions;
using Nexus.Redis.Connections;
using StackExchange.Redis;
using Volo.Abp.Modularity;
using Xunit;

namespace Nexus.Redis.Tests.Connections;

[Collection("Redis")]
public sealed class RedisTelemetryTests
{
    public RedisTelemetryTests()
    {
    }

    [Fact]
    public async Task Shared_database_reports_one_child_and_measurement_per_commandAsync()
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        await using (var environment = new TestEnvironment())
        {
            var redis = await environment.StartRedisAsync();
            var app = await StartAsync(environment, receiver);
            var owner = app.Services.GetRequiredService<RedisConnection>();
            var clients = await redis.ExecAsync(["redis-cli", "CLIENT", "LIST"]);
            Assert.Single(clients.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries));

            using var source = new ActivitySource("Nexus.Test");
            using var parent = source.StartActivity("test.cache");
            var db = (await owner.GetAsync()).GetDatabase();
            Assert.True(await db.StringSetAsync("key-marker", "content-marker"));
            Assert.Equal("content-marker", (string?)await db.StringGetAsync("key-marker"));
            Assert.True(await db.KeyExpireAsync("key-marker", TimeSpan.FromMinutes(1)));
            Assert.True(await db.KeyDeleteAsync("key-marker"));
        }

        var root = Assert.Single(receiver.Spans, s => s.Name == "test.cache");
        var commands = receiver.Spans.Where(s => s.Name == "redis.command").ToList();
        Assert.Equal(["DEL", "EXPIRE", "GET", "SET"],
            commands.Select(s => s.Attributes.Single(a => a.Key == "nexus.redis.command").Value.Text).Order());
        Assert.All(commands, span =>
        {
            Assert.Equal(root.SpanId, span.ParentSpanId);
            Assert.Equal(root.TraceId, span.TraceId);
            Assert.True(span.End > span.Start);
            Assert.Contains(span.Attributes, a => a.Key == "nexus.redis.result" && a.Value.Text == "success");
        });
        var duration = receiver.Instruments.Last(i => i.Name == "nexus.redis.command.duration");
        Assert.Equal("s", duration.Unit);
        Assert.Equal(4, duration.Histogram.Points.Count);
        Assert.All(duration.Histogram.Points, point =>
        {
            Assert.Equal(1UL, point.Count);
            Assert.True(point.Sum > 0);
            Assert.Contains(0.1, point.Bounds);
        });
    }

    [Fact]
    public async Task Only_ticket_reads_count_hits_and_misses_without_exporting_keys_or_tokensAsync()
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        string key;
        await using (var environment = new TestEnvironment())
        {
            var redis = await environment.StartRedisAsync();
            Assert.Contains("OK", (await redis.ExecAsync(["redis-cli", "CONFIG", "SET", "requirepass", "password-marker"])).Stdout);
            environment.Settings["ConnectionStrings:Redis"] += ",password=password-marker";
            var app = await StartAsync(environment, receiver, bff: true);
            var store = app.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
                .Get("session").SessionStore!;
            var db = (await app.Services.GetRequiredService<RedisConnection>().GetAsync()).GetDatabase();
            var now = DateTimeOffset.UtcNow;
            var props = new AuthenticationProperties { ExpiresUtc = now.AddMinutes(5) };
            props.StoreTokens([
                new AuthenticationToken { Name = "access_token", Value = "access-marker" },
                new AuthenticationToken { Name = "refresh_token", Value = "refresh-marker" },
                new AuthenticationToken { Name = "expires_at", Value = now.AddMinutes(3).ToString("O") }
            ]);
            var identity = new ClaimsIdentity([new Claim("sid", Guid.NewGuid().ToString())], "session");
            key = await store.StoreAsync(new AuthenticationTicket(new ClaimsPrincipal(identity), props, "session"));
            Assert.InRange((await db.KeyTimeToLiveAsync(key))!.Value.TotalSeconds, 240, 300);
            Assert.True(await db.StringSetAsync("key-marker", "content-marker"));
            Assert.Equal("content-marker", (string?)await db.StringGetAsync("key-marker"));
            Assert.Equal("access-marker", (await store.RetrieveAsync(key))?.Properties.GetTokenValue("access_token"));
            await store.RemoveAsync(key);
            Assert.Null(await store.RetrieveAsync(key));
        }

        var lookups = receiver.Instruments.Last(i => i.Name == "nexus.redis.cache.lookups");
        Assert.Equal(2, lookups.Sum.Points.Count);
        foreach (var result in new[] { "hit", "miss" })
            Assert.Equal(1, lookups.Sum.Points.Single(p => p.Attributes.Any(a => a.Value.Text == result)).Integer);
        var commands = receiver.Spans.Where(s => s.Name == "redis.command");
        Assert.Equal(["DEL", "EXPIRE", "GET", "GET", "GET", "SADD", "SET", "SET", "TTL"],
            commands.Select(s => s.Attributes.Single(a => a.Key == "nexus.redis.command").Value.Text).Order());
        Assert.NotEmpty(receiver.Records);
        Assert.All(receiver.Payloads, bytes =>
        {
            var payload = Encoding.UTF8.GetString(bytes);
            Assert.DoesNotContain("-marker", payload);
            Assert.DoesNotContain(key, payload);
        });
    }

    [Fact]
    public async Task Connection_failure_command_timeout_and_recovery_are_distinctAsync()
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        await using (var environment = new TestEnvironment())
        {
            var redis = await environment.StartRedisAsync();
            environment.Settings["ConnectionStrings:Redis"] += ",connectRetry=0,connectTimeout=3000,asyncTimeout=1000";
            var app = await StartAsync(environment, receiver);
            var owner = app.Services.GetRequiredService<RedisConnection>();
            Assert.Contains("OK", (await redis.ExecAsync(["redis-cli", "CONFIG", "SET", "requirepass", "blocked-marker"])).Stdout);
            await Assert.ThrowsAsync<RedisConnectionException>(() => owner.GetAsync());
            Assert.Contains("OK", (await redis.ExecAsync(["redis-cli", "-a", "blocked-marker", "CONFIG", "SET", "requirepass", ""])).Stdout);
            var db = (await owner.GetAsync()).GetDatabase();

            Assert.Contains("OK", (await redis.ExecAsync(["redis-cli", "CLIENT", "PAUSE", "10000", "ALL"])).Stdout);
            await Assert.ThrowsAsync<RedisTimeoutException>(() => db.StringGetAsync("timeout-marker"));
            Assert.Contains("OK", (await redis.ExecAsync(["redis-cli", "CLIENT", "UNPAUSE"])).Stdout);
            Assert.True(await db.StringSetAsync("fault-marker", "content-marker"));
            await Assert.ThrowsAsync<RedisServerException>(() => db.SetMembersAsync("fault-marker"));
            Assert.Equal("content-marker", (string?)await db.StringGetAsync("fault-marker"));
        }

        var connections = receiver.Spans.Where(s => s.Name == "redis.connect").ToList();
        Assert.Equal(2, connections.Count);
        Assert.Single(connections, s => s.Status?.Code == 2 && s.Attributes.Any(a => a.Value.Text == "connection_error"));
        var commands = receiver.Spans.Where(s => s.Name == "redis.command").ToList();
        Assert.Equal(4, commands.Count);
        Assert.Single(commands, s => s.Status?.Code == 2 && s.Attributes.Any(a => a.Value.Text == "timeout"));
        Assert.Single(commands, s => s.Status?.Code == 2 && s.Attributes.Any(a => a.Value.Text == "failure"));
        Assert.Single(commands, s => s.Attributes.Any(a => a.Value.Text == "GET") && s.Attributes.Any(a => a.Value.Text == "success"));
        var duration = receiver.Instruments.Last(i => i.Name == "nexus.redis.command.duration");
        Assert.Single(duration.Histogram.Points, p => p.Attributes.Any(a => a.Value.Text == "timeout"));
        Assert.Contains(receiver.Records, r => r.Body.Text.Contains("could not be established"));
        Assert.All(receiver.Payloads, bytes => Assert.DoesNotContain("-marker", Encoding.UTF8.GetString(bytes)));
    }

    [Fact]
    public async Task Redis_trace_switch_preserves_independent_metrics_on_the_second_hostAsync()
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        await using (var environment = new TestEnvironment())
        {
            await environment.StartRedisAsync();
            var first = await StartAsync(environment, receiver);
            var second = await StartAsync(environment, receiver, trace: false);
            await Task.WhenAll(PingAsync(first, 1), PingAsync(second, 2));

            static async Task PingAsync(WebApplication host, int count)
            {
                using var scope = host.Services.GetRequiredService<TelemetryHost>().Enter();
                var db = (await host.Services.GetRequiredService<RedisConnection>().GetAsync()).GetDatabase();
                await Task.WhenAll(Enumerable.Range(0, count).Select(_ => db.PingAsync()));
            }
        }
        var span = Assert.Single(receiver.Traces.Where(r => r.Resource.Attributes.Any(a => a.Value.Text == "nexus-cache"))
            .SelectMany(r => r.Scopes).SelectMany(s => s.Spans), s => s.Name == "redis.command");
        Assert.Contains(span.Attributes, a => a.Value.Text == "PING");
        Assert.DoesNotContain(receiver.Traces.Where(r => r.Resource.Attributes.Any(a => a.Value.Text == "nexus-second"))
            .SelectMany(r => r.Scopes).SelectMany(s => s.Spans), s => s.Name.StartsWith("redis.", StringComparison.Ordinal));
        foreach (var (name, count) in new[] { ("nexus-cache", 1UL), ("nexus-second", 2UL) })
        {
            var histogram = receiver.Metrics.Where(r => r.Resource.Attributes.Any(a => a.Value.Text == name))
                .SelectMany(r => r.Scopes).SelectMany(s => s.Metrics).Last(m => m.Name == "nexus.redis.command.duration");
            Assert.Equal(count, Assert.Single(histogram.Histogram.Points).Count);
        }
    }

    private static async Task<WebApplication> StartAsync(TestEnvironment environment, OtlpReceiver receiver,
        bool bff = false, bool trace = true)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Host.UseAutofac();
        builder.Configuration["ConnectionStrings:Redis"] = environment.Settings["ConnectionStrings:Redis"];
        receiver.Configure(builder.Configuration, trace ? "nexus-cache" : "nexus-second");
        builder.Configuration["Nexus:Observability:Tracing:Redis"] = trace.ToString();
        builder.Services.ConfigureNexusTelemetry(policy => policy.AllowOperation("test.cache"));
        if (bff)
        {
            builder.Configuration["Issuer"] = "https://issuer.example.org/";
            builder.Configuration["Test:Secret"] = "secret-marker";
            builder.AddBff("Test");
            await builder.AddApplicationAsync<TicketModule>();
        }
        else
            await builder.AddApplicationAsync<NexusRedisTestsModule>();
        var app = builder.Build();
        await app.InitializeApplicationAsync();
        await environment.StartHostAsync(app);
        return app;
    }

    [DependsOn(typeof(NexusRedisTestsModule), typeof(NexusBffModule))]
    public sealed class TicketModule : AbpModule
    {
        public TicketModule()
        {
        }
    }
}
