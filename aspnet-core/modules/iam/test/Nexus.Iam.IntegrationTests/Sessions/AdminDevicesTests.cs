using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.Auditing;
using Nexus.Iam.IntegrationTests.Fixtures;
using Volo.Abp.Identity;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Sessions;

public class AdminDevicesTests
{
    public AdminDevicesTests()
    {
    }

    private const string Sessions = "/api/iam/sessions";

    [Fact]
    public async Task Session_query_and_force_logout_require_independent_permissions_and_are_audited()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var anonymous = fixture.Api();
        Assert.Equal(401, (int)(await anonymous.GetAsync(Sessions)).StatusCode);
        using var api = (await fixture.LoginAsync()).Api;
        using var replica = await fixture.ReplicaAsync(api);
        var actor = Guid.Empty;
        var id = Guid.NewGuid();
        await Inspection.RunAsync<IdentityFixture>(fixture.Settings, async services =>
        {
            var users = services.Users;
            actor = (await users.FindByNameAsync("reader"))!.Id;
            var target = new IdentityUser(id, "target", "target@example.org");
            Assert.True((await users.CreateAsync(target, fixture.Password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(target, "Reader")).Succeeded);
        });
        var first = await fixture.LoginAsync("target");
        var second = await fixture.LoginAsync("target");
        using var queryDenied = await api.GetAsync(Sessions);
        Assert.Equal(403, (int)queryDenied.StatusCode);
        await fixture.GrantAsync("IAM.Sessions");
        var list = await api.GetFromJsonAsync<JsonElement>(Sessions);
        Assert.Equal(3, list.GetProperty("total").GetInt32());
        Assert.Equal("target", list.GetProperty("items")[0].GetProperty("userName").GetString());
        Assert.Equal(400, (int)(await api.GetAsync(Sessions + "?page=0")).StatusCode);
        var path = $"/api/iam/users/{id}/force-logout";
        Assert.Equal(401, (int)(await anonymous.PostAsync(path, null)).StatusCode);
        using var logoutDenied = await api.PostAsync(path, null);
        Assert.Equal(403, (int)logoutDenied.StatusCode);
        await fixture.GrantAsync("IAM.Users");

        using var peer = await fixture.AuthReplicaAsync();
        Task<HttpResponseMessage> Refresh(HttpClient server, string token) => server.PostAsync("/connect/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = "iam-web", ["client_secret"] = fixture.Settings["IAM:Secret"]!,
                ["grant_type"] = "refresh_token", ["refresh_token"] = token
            }));
        var proof = await Refresh(peer, first.Refresh);
        proof.EnsureSuccessStatusCode();
        var rotated = (await proof.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("refresh_token").GetString()!;
        var race = await Task.WhenAll(replica.PostAsync(path, null), Refresh(peer, second.Refresh));
        Assert.Equal(204, (int)race[0].StatusCode);
        Assert.True((int)race[1].StatusCode is 200 or 400);
        var remaining = race[1].IsSuccessStatusCode
            ? (await race[1].Content.ReadFromJsonAsync<JsonElement>()).GetProperty("refresh_token").GetString()!
            : second.Refresh;
        Assert.Equal(400, (int)(await Refresh(peer, rotated)).StatusCode);
        Assert.Equal(400, (int)(await Refresh(peer, remaining)).StatusCode);
        Assert.Equal(401, (int)(await first.Api.GetAsync(Sessions)).StatusCode);
        first.Api.Dispose();
        var live = await api.GetFromJsonAsync<JsonElement>(Sessions);
        Assert.Equal(1, live.GetProperty("total").GetInt32());
        Assert.Equal(401, (int)(await second.Api.GetAsync(Sessions)).StatusCode);
        second.Api.Dispose();
        await Inspection.RunAsync<AuditFixture>(fixture.Settings, async services =>
        {
            var grants = services.Authorizations;
            var count = 0;
            await foreach (var grant in grants.FindBySubjectAsync(id.ToString()))
            {
                Assert.Equal("revoked", await grants.GetStatusAsync(grant));
                count++;
            }
            Assert.True(count >= 2);
        });
        await fixture.GrantAsync("IAM.Audit");
        var rows = await api.GetFromJsonAsync<AuditRowDto[]>("/api/iam/audit");
        void AssertEvent(HttpResponseMessage response, string action, string target, string result)
        {
            var row = Assert.Single(rows!, x => x.Action == action);
            var requestId = Assert.Single(response.Headers.GetValues("X-Correlation-Id"));
            Assert.False(string.IsNullOrWhiteSpace(requestId));
            Assert.Equal(requestId, row.RequestId);
            Assert.Single(rows!, x => x.RequestId == requestId);
            Assert.Equal(result, row.Result);
            Assert.Equal(actor, row.ActorId);
            Assert.Equal(target, row.Target);
        }
        AssertEvent(queryDenied, "SessionQueryDenied", "reader", "拒绝");
        AssertEvent(logoutDenied, "ForceLogoutDenied", id.ToString(), "拒绝");
        AssertEvent(race[0], "ForceLogout", "target", "成功");
    }
}
