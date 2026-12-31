using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.Roles;
using Nexus.Integration.TestBase.Fixtures;
using StackExchange.Redis;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Roles;

public sealed class TemporaryRoleApiTests
{
    public TemporaryRoleApiTests()
    {
    }

    [Fact]
    public async Task Both_replicas_apply_the_window_on_the_first_request_without_a_change_message()
    {
        await using var cache = new TestEnvironment();
        var redis = await cache.StartRedisAsync();
        await using var fixture = new AdminFixture();
        fixture.Settings["ConnectionStrings:AuthorizationRedis"] = redis.GetConnectionString();
        var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var clock = new FakeTimeProvider(now);
        void Configure(IServiceCollection services) => services.AddSingleton<TimeProvider>(clock);
        await fixture.StartAsync(configureApi: Configure);
        await Inspection.RunAsync<IdentityFixture>(fixture.Settings, services =>
            services.Permissions.SeedAsync("R", "系统管理员", ["IAM.Organizations"]));
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        using var employee = (await fixture.LoginAsync()).Api;
        using var replica = await fixture.ReplicaAsync(employee, Configure);
        const string organizations = "/api/iam/organizations";
        var user = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=reader"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        var member = $"{organizations}/members/{user}";
        var path = $"{member}/roles";
        (await admin.PostAsJsonAsync(organizations, new { name = "北厂", kind = "工厂" })).EnsureSuccessStatusCode();
        var org = (await admin.GetFromJsonAsync<JsonElement>(organizations)).GetProperty("items")[0].GetProperty("id").GetGuid();
        (await admin.PutAsJsonAsync(member, new { primaryId = org, organizationIds = new[] { org }, version = 0 }))
            .EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync("/api/iam/roles", new { name = "主管", permissions = new[] { "IAM.Audit" } }))
            .EnsureSuccessStatusCode();
        var role = (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/roles"))!
            .Single(r => r.GetProperty("name").GetString() == "主管").GetProperty("id").GetGuid();
        var start = now.AddMinutes(1);
        var end = now.AddMinutes(2);
        var grant = new GrantScopedRoleInput(org, role, "临时代理", 1, start.ToOffset(TimeSpan.FromHours(8)), end);
        (await admin.PostAsJsonAsync(path, grant)).EnsureSuccessStatusCode();

        using var connection = await ConnectionMultiplexer.ConnectAsync(redis.GetConnectionString() + ",allowAdmin=true");
        var server = connection.GetServer(connection.GetEndPoints()[0]);
        async Task<long> HitsAsync() => long.Parse((await server.InfoAsync("stats")).Single()
            .Single(metric => metric.Key == "keyspace_hits").Value);

        async Task CheckBothAsync(bool expected, bool warm = true)
        {
            foreach (var client in new[] { employee, replica })
            {
                var before = await HitsAsync();
                var result = await client.GetFromJsonAsync<JsonElement>("/api/iam/role-scopes");
                var permissions = result.GetProperty("permissions");
                Assert.Equal(expected, permissions.TryGetProperty("IAM.Audit", out var scopes));
                if (expected) Assert.Equal([org], scopes.Deserialize<Guid[]>()!);
                if (warm) Assert.True(await HitsAsync() > before, "Expected an authorization Redis hit");
            }
        }

        await CheckBothAsync(false, warm: false);
        await CheckBothAsync(false);
        clock.SetUtcNow(start);
        await CheckBothAsync(true);
        clock.SetUtcNow(end);
        await CheckBothAsync(false);

        var history = path + "/history";
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync(history)).StatusCode);
        Assert.Empty((await admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("items").EnumerateArray().ToArray());
        var adminId = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=admin"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        var expired = Assert.Single((await admin.GetFromJsonAsync<JsonElement>(history))
            .GetProperty("items").EnumerateArray());
        Assert.Equal("Temporary", expired.GetProperty("source").GetString());
        Assert.Equal(adminId, expired.GetProperty("grantedBy").GetGuid());
        Assert.Equal("临时代理", expired.GetProperty("reason").GetString());
        Assert.Equal(start, expired.GetProperty("startsAt").GetDateTimeOffset());
        Assert.Equal(end, expired.GetProperty("endsAt").GetDateTimeOffset());

        var permanent = new GrantScopedRoleInput(org, role, "主管任职", 1);
        (await admin.PostAsJsonAsync(path, permanent)).EnsureSuccessStatusCode();
        var extra = new GrantScopedRoleInput(org, role, "临时交接", 1, end, end.AddMinutes(1));
        (await admin.PostAsJsonAsync(path, extra)).EnsureSuccessStatusCode();
        var overlap = (await admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(2, overlap.Length);
        var revocable = overlap.Single(a => a.GetProperty("source").GetString() == "Temporary");
        var id = revocable.GetProperty("id").GetGuid();
        (await admin.DeleteAsync($"{path}/{id}")).EnsureSuccessStatusCode();
        await CheckBothAsync(true, warm: false);

        (await admin.PostAsJsonAsync(path, extra)).EnsureSuccessStatusCode();
        clock.SetUtcNow(end.AddMinutes(1));
        await CheckBothAsync(true, warm: false);
        var remaining = Assert.Single((await admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("items").EnumerateArray().ToArray());
        Assert.Equal("Direct", remaining.GetProperty("source").GetString());
        var page = await admin.GetFromJsonAsync<JsonElement>(history);
        Assert.Equal(4, page.GetProperty("total").GetInt32());
        var all = page.GetProperty("items").EnumerateArray();
        var revoked = all.Single(a => a.GetProperty("id").GetGuid() == id);
        Assert.Equal(end, revoked.GetProperty("revokedAt").GetDateTimeOffset());
        Assert.Equal(adminId, revoked.GetProperty("revokedBy").GetGuid());
    }
}
