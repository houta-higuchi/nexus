using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.TestBase.Timing;
using Volo.Abp.Identity;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Authentication;

public class ProtectionTests
{
    public ProtectionTests()
    {
    }

    private static async Task<HttpClient> ClientAsync(AdminFixture fixture)
    {
        var client = fixture.Auth();
        var context = await client.GetAsync("/auth/context");
        var data = await context.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Add("Cookie", context.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", data.GetProperty("csrfToken").GetString());
        return client;
    }

    private static async Task RejectAsync(HttpClient client, string userName, string password)
    {
        var response = await client.PostAsJsonAsync("/auth/login", new { userName, password });
        Assert.Equal(401, (int)response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Success_clears_failures_and_five_failures_lock_for_fifteen_minutes()
    {
        var clock = new TestClock();
        await using var fixture = new AdminFixture();
        await fixture.StartAsync(clock);
        using var client = await ClientAsync(fixture);
        await RejectAsync(client, "unknown", "wrong");
        for (var i = 0; i < 4; i++) await RejectAsync(client, "Reader", "wrong");
        using var api = (await fixture.LoginAsync()).Api;
        for (var i = 0; i < 4; i++) await RejectAsync(client, "reader", "wrong");
        Assert.Equal(403, (int)(await api.GetAsync("/api/iam/users")).StatusCode);
        await RejectAsync(client, "READER", "wrong");
        clock.Elapsed = TimeSpan.FromMinutes(14);
        await RejectAsync(client, "reader", fixture.Password);
        clock.Elapsed = TimeSpan.FromMinutes(15);
        using var restored = (await fixture.LoginAsync()).Api;
        await Inspection.RunAsync<AuditFixture>(fixture.Settings, async services =>
        {
            var logs = await services.Logs.GetListAsync(maxResultCount: 100);
            foreach (var action in new[] { "UnknownUser", "Locked", "AccountLocked", "BadPassword" })
                Assert.Contains(logs, x => x.Action == action);
        });
    }

    [Fact]
    public async Task Rejected_password_reset_preserves_the_original_login_and_records_no_success()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        await fixture.GrantAsync("IAM.Users", "IAM.Audit");
        using var api = (await fixture.LoginAsync()).Api;
        var page = await api.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=reader");
        var id = Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();

        using var reset = await api.PutAsJsonAsync($"/api/iam/users/{id}/password", new { password = "password123456789" });
        Assert.Equal(400, (int)reset.StatusCode);

        using var originalLogin = (await fixture.LoginAsync()).Api;
        var rows = await originalLogin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        Assert.DoesNotContain(rows!, row => row.GetProperty("action").GetString() == "PasswordReset");
    }

    [Fact]
    public async Task Recovery_requires_permission_and_a_new_strong_password_before_login()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var api = (await fixture.LoginAsync()).Api;
        const string root = "/api/iam/users";
        var temp = "quietforestpath";
        var path = root + "/" + Guid.NewGuid();
        Task<HttpResponseMessage> Reset(string password) => api.PutAsJsonAsync(path + "/password", new { password });
        Task<HttpResponseMessage> Unlock() => api.PutAsJsonAsync(path + "/unlock", new { });
        Assert.Equal(403, (int)(await Reset(temp)).StatusCode);
        Assert.Equal(403, (int)(await Unlock()).StatusCode);
        await fixture.GrantAsync("IAM.Users");
        var password = "Initial!" + Guid.NewGuid();
        (await api.PostAsJsonAsync(root, new { userName = "target", name = "张三", password })).EnsureSuccessStatusCode();
        var item = (await api.GetFromJsonAsync<JsonElement>(root + "?userName=target")).GetProperty("items")[0];
        path = root + "/" + item.GetProperty("id").GetGuid();
        using var client = await ClientAsync(fixture);
        Task<HttpResponseMessage> Login(string password, string? newPassword = null) =>
            client.PostAsJsonAsync("/auth/login", new { userName = "target", password, newPassword });
        (await api.PutAsJsonAsync(path + "/active", new { isActive = false })).EnsureSuccessStatusCode();
        await RejectAsync(client, "target", password);
        (await api.PutAsJsonAsync(path + "/active", new { isActive = true })).EnsureSuccessStatusCode();
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => RejectAsync(client, "target", "wrong")));
        await RejectAsync(client, "target", password);
        Assert.Equal(204, (int)(await Unlock()).StatusCode);
        (await Login(password)).EnsureSuccessStatusCode();
        foreach (var weak in new[] { "quietforestpat", "password123456789", new string('x', 128) + "y" })
            Assert.Equal(400, (int)(await Reset(weak)).StatusCode);
        Assert.Equal(204, (int)(await Reset(temp)).StatusCode);
        await RejectAsync(client, "target", password);
        foreach (var invalid in new[] { null, temp, "password123456789" })
        {
            var response = await Login(temp, invalid);
            Assert.Equal(409, (int)response.StatusCode);
            Assert.False(response.Headers.Contains("Set-Cookie"));
            Assert.Equal("password", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("step").GetString());
        }
        var next = new string('x', 127) + "y";
        (await Login(temp, next)).EnsureSuccessStatusCode();
        await RejectAsync(client, "target", temp);
        (await Login(next)).EnsureSuccessStatusCode();
        await Inspection.RunAsync<AuditFixture>(fixture.Settings, async services =>
        {
            var logs = await services.Logs.GetListAsync(maxResultCount: 100);
            foreach (var action in new[] { "Disabled", "AccountUnlocked", "PasswordReset", "PasswordChanged" })
                Assert.Contains(logs, x => x.Action == action && x.UserName == "target");
            Assert.DoesNotContain(temp, JsonSerializer.Serialize(logs));
        });
    }

    [Fact]
    public async Task Throttle_unknown_accounts_and_shared_sources_independently()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var client = await ClientAsync(fixture);
        for (var i = 0; i < 16; i++) await RejectAsync(client, i % 2 == 0 ? "ghost" : "Ghost", "wrong");
        for (var i = 0; i < 15; i++) await RejectAsync(client, $"unknown{i}", "wrong");
        await RejectAsync(client, "reader", fixture.Password);
        await Inspection.RunAsync<AuditFixture>(fixture.Settings, async services =>
        {
            var logs = await services.Logs.GetListAsync(maxResultCount: 100);
            Assert.Contains(logs, x => x.Action == "AccountThrottled");
            Assert.Contains(logs, x => x.Action == "SourceThrottled" && x.UserName == "reader");
        });
    }
}
