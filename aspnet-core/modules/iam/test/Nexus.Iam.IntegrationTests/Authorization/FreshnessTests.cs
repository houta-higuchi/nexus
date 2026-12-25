using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Integration.TestBase.Fixtures;
using Npgsql;
using StackExchange.Redis;
using Volo.Abp.Identity;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Authorization;

public sealed class FreshnessTests
{
    private const string Roles = "/api/iam/roles";
    private const string Users = "/api/iam/users";

    public FreshnessTests()
    {
    }

    [Fact]
    public async Task Application_status_and_subject_are_checked_on_each_independent_decisionAsync()
    {
        await using var cache = new TestEnvironment();
        var redis = await cache.StartRedisAsync();
        await using var fixture = new AdminFixture();
        fixture.Settings["ConnectionStrings:AuthorizationRedis"] = redis.GetConnectionString();
        await fixture.StartAsync();
        await fixture.GrantAsync("IAM.Applications", "Desk.Access");
        using var api = (await fixture.LoginAsync()).Api;
        const string path = "/api/iam/applications";
        static object Desk(bool enabled) => new { code = "Desk", name = "Desk", home = "https://desk.example.org/", enabled };
        (await api.PostAsJsonAsync(path, Desk(true))).EnsureSuccessStatusCode();

        async Task VerifyAsync(bool enabled)
        {
            await Inspection.RunAsync<ManagementFixture>(fixture.Settings, async services =>
            {
                var reader = (await services.Users.FindByNameAsync("reader"))!;
                var admin = (await services.Users.FindByNameAsync("admin"))!;
                Assert.Equal(enabled ? new[] { "Desk.Access" } : [], await services.Access.PermissionsAsync(reader.Id, "Desk"));
                Assert.Empty(await services.Access.PermissionsAsync(admin.Id, "Desk"));
                Assert.Equal(["IAM.Access", "IAM.Applications"], (await services.Access.PermissionsAsync(reader.Id, "IAM")).Order());
            });
        }

        await VerifyAsync(true);
        (await api.PutAsJsonAsync(path + "/Desk", Desk(false))).EnsureSuccessStatusCode();
        await VerifyAsync(false);
    }

    [Fact]
    public async Task Warm_grants_follow_shared_role_and_assignment_changes_without_a_brokerAsync()
    {
        await using var cache = new TestEnvironment();
        var redis = await cache.StartRedisAsync();
        var endpoint = redis.GetConnectionString() + ",connectRetry=1,asyncTimeout=3000,connectTimeout=5000";
        await using var fixture = new AdminFixture();
        fixture.Settings["ConnectionStrings:AuthorizationRedis"] = endpoint;
        await fixture.StartAsync();
        await fixture.GrantAsync("IAM.Users", "IAM.Roles", "IAM.Audit");
        await Inspection.RunAsync<IdentityFixture>(fixture.Settings, async services =>
        {
            var second = new IdentityUser(Guid.NewGuid(), "second", "second@example.org");
            Assert.True((await services.Users.CreateAsync(second, fixture.Password)).Succeeded);
            Assert.True((await services.Users.AddToRoleAsync(second, "Reader")).Succeeded);
        });

        using var api = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        using var reader = (await fixture.LoginAsync()).Api;
        using var second = (await fixture.LoginAsync("second")).Api;
        using var other = await fixture.ReplicaAsync(reader);
        var id = (await api.GetFromJsonAsync<JsonElement>(Users + "?userName=reader"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        var role = (await api.GetFromJsonAsync<JsonElement>(Roles)).EnumerateArray()
            .Single(item => item.GetProperty("name").GetString() == "Reader").GetProperty("id").GetGuid();

        (await api.PostAsJsonAsync(Roles, new { name = "Backup", permissions = new[] { "IAM.Roles" } })).EnsureSuccessStatusCode();
        async Task AssignAsync(params string[] roles) =>
            (await api.PutAsJsonAsync($"{Users}/{id}/roles", new { roles })).EnsureSuccessStatusCode();
        await AssignAsync("Reader", "Backup");
        static async Task CheckAsync(HttpClient client, string path, HttpStatusCode expected)
        {
            using var response = await client.GetAsync(path);
            Assert.Equal(expected, response.StatusCode);
        }

        using var connection = await ConnectionMultiplexer.ConnectAsync(endpoint + ",allowAdmin=true");
        var server = connection.GetServer(connection.GetEndPoints()[0]);
        async Task<long> HitsAsync() => long.Parse((await server.InfoAsync("stats")).Single()
            .Single(metric => metric.Key == "keyspace_hits").Value);
        await CheckAsync(other, Users, HttpStatusCode.OK);
        var before = await HitsAsync();
        await CheckAsync(other, Users, HttpStatusCode.OK);
        Assert.True(await HitsAsync() > before, "Expected a hit in the isolated authorization Redis");
        await CheckAsync(second, Users, HttpStatusCode.OK);

        (await api.PutAsJsonAsync($"{Roles}/{role}", new { permissions = new[] { "IAM.Access", "IAM.Audit" } }))
            .EnsureSuccessStatusCode();
        await CheckAsync(other, Users, HttpStatusCode.Forbidden);
        await CheckAsync(second, Users, HttpStatusCode.Forbidden);
        await CheckAsync(second, Roles, HttpStatusCode.Forbidden);
        await CheckAsync(other, Roles, HttpStatusCode.OK);
        await AssignAsync("Reader");
        await CheckAsync(other, Roles, HttpStatusCode.Forbidden);
        await CheckAsync(other, "/api/iam/audit", HttpStatusCode.OK);

        // Simulate an unavailable authority while previously permitted results are still hot.
        await using var db = new NpgsqlConnection(fixture.Settings["ConnectionStrings:Default"]);
        await db.OpenAsync();
        async Task ExecuteAsync(string sql)
        {
            await using var command = new NpgsqlCommand(sql, db);
            await command.ExecuteNonQueryAsync();
        }
        await ExecuteAsync("ALTER TABLE iam_authorization_versions RENAME TO unavailable");
        await CheckAsync(other, "/api/iam/audit", HttpStatusCode.ServiceUnavailable);
        await ExecuteAsync("ALTER TABLE unavailable RENAME TO iam_authorization_versions");

        await redis.StopAsync();
        await CheckAsync(other, "/api/iam/audit", HttpStatusCode.OK);
        (await api.PutAsJsonAsync($"{Roles}/{role}", new { permissions = new[] { "IAM.Access" } })).EnsureSuccessStatusCode();
        await CheckAsync(other, "/api/iam/audit", HttpStatusCode.Forbidden);
    }
}
