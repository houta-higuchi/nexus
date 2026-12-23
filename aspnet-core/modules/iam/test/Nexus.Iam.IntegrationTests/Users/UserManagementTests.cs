using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.Pagination;
using Nexus.Iam.Users;
using Volo.Abp.Identity;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Users;

public class UserManagementTests
{
    public UserManagementTests()
    {
    }

    private const string Users = "/api/iam/users";

    [Fact]
    public async Task List_requires_current_permission_and_exposes_only_profile_and_status()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var anonymous = fixture.Api();
        Assert.Equal(401, (int)(await anonymous.GetAsync(Users)).StatusCode);
        using var api = (await fixture.LoginAsync()).Api;
        Assert.Equal(403, (int)(await api.GetAsync(Users)).StatusCode);
        await fixture.GrantAsync("IAM.Users");
        var page = await api.GetFromJsonAsync<JsonElement>(Users + "?page=2&pageSize=1");
        Assert.Equal(2, page.GetProperty("total").GetInt32());
        var userPage = page.Deserialize<PageResultDto<UserSummaryDto>>(JsonSerializerOptions.Web)!;
        Assert.Equal("reader", Assert.Single(userPage.Items).UserName);
        var serialized = JsonSerializer.SerializeToElement(userPage, JsonSerializerOptions.Web);
        Assert.Equal(2, serialized.GetProperty("total").GetInt32());
        Assert.Equal("reader", Assert.Single(serialized.GetProperty("items").EnumerateArray()).GetProperty("userName").GetString());
        var reader = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal("reader", reader.GetProperty("userName").GetString());
        Assert.True(reader.GetProperty("isActive").GetBoolean());
        Assert.Equal("Reader", Assert.Single(reader.GetProperty("roles").EnumerateArray()).GetString());
        foreach (var key in new[] { "creationTime", "lastModificationTime", "lastLoginTime" })
            Assert.True(reader.GetProperty(key).GetDateTime() <= DateTime.UtcNow);
        Assert.DoesNotContain("password", page.ToString(), StringComparison.OrdinalIgnoreCase);
        page = await api.GetFromJsonAsync<JsonElement>(Users + "?userName=EAD");
        Assert.Equal(1, page.GetProperty("total").GetInt32());
        Assert.Equal(400, (int)(await api.GetAsync(Users + "?pageSize=101")).StatusCode);
    }

    [Fact]
    public async Task Create_and_edit_validate_required_fields_and_unique_contacts()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var api = (await fixture.LoginAsync()).Api;
        var secret = "Ab1!" + Guid.NewGuid();
        object Profile(string userName = "alice", string name = "张三", string? email = null,
            string? phoneNumber = null, bool omitPassword = false) =>
            new { userName, name, email, phoneNumber, password = omitPassword ? null : secret };
        async Task Create(object body, int status)
        {
            var response = await api.PostAsJsonAsync(Users, body);
            Assert.Equal(status, (int)response.StatusCode);
            Assert.DoesNotContain(secret, await response.Content.ReadAsStringAsync());
        }
        await Create(Profile(), 403);
        await fixture.GrantAsync("IAM.Users");
        await Create(Profile(" "), 400);
        await Create(Profile(name: ""), 400);
        await Create(Profile(omitPassword: true), 400);
        await Create(Profile(), 204);
        await Create(Profile("ALICE"), 409);
        await Create(Profile("bob"), 204);
        await fixture.GrantAsync("IAM.Audit");
        var audit = await api.GetStringAsync("/api/iam/audit");
        Assert.Contains("UserCreated", audit);
        Assert.DoesNotContain(secret, audit);
        var page = await api.GetFromJsonAsync<JsonElement>(Users + "?userName=alice");
        var item = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("email").ValueKind);
        var path = Users + "/" + item.GetProperty("id").GetGuid();
        async Task Edit(object profile, int status) =>
            Assert.Equal(status, (int)(await api.PutAsJsonAsync(path, profile)).StatusCode);
        await Edit(Profile("bob"), 409);
        await Edit(Profile(name: " "), 400);
        await Edit(Profile(""), 400);
        await Edit(Profile("alice2", "李四", "hello@example.com", "13000000000"), 204);
        await Create(Profile("charlie", email: "HELLO@example.com"), 409);
        await Create(Profile("charlie", phoneNumber: "13000000000"), 409);
        await Edit(Profile("alice2", email: "reader@example.org"), 409);
        page = await api.GetFromJsonAsync<JsonElement>(Users + "?userName=alice2");
        Assert.Equal("李四", Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());
    }

    [Fact]
    public async Task Concurrent_disable_and_delete_leave_one_effective_administrator()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        await fixture.GrantAsync("IAM.Users");
        using var api = (await fixture.LoginAsync()).Api;
        async Task<Guid> Id(string name) => (await api.GetFromJsonAsync<JsonElement>(Users + "?userName=" + name))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        var first = await Id("admin");
        Task<HttpResponseMessage> Disable(Guid id) => api.PutAsJsonAsync($"{Users}/{id}/active", new { isActive = false });
        Task<HttpResponseMessage> Delete(Guid id) => api.DeleteAsync($"{Users}/{id}");
        Assert.Equal(409, (int)(await Disable(first)).StatusCode);
        Assert.Equal(409, (int)(await Delete(first)).StatusCode);
        (await api.PostAsJsonAsync(Users, new { userName = "backup", name = "备用管理员", password = "Ab1!" + Guid.NewGuid() }))
            .EnsureSuccessStatusCode();
        var second = await Id("backup");
        await Inspection.RunAsync<IdentityFixture>(fixture.Settings, async services =>
        {
            var users = services.Users;
            Assert.True((await users.AddToRoleAsync((await users.FindByIdAsync(second.ToString()))!, "系统管理员")).Succeeded);
        });
        var outcomes = await Task.WhenAll(Disable(first), Delete(second));
        Assert.Equal(new[] { 204, 409 }, outcomes.Select(r => (int)r.StatusCode).Order());
        var page = await api.GetFromJsonAsync<JsonElement>(Users);
        Assert.Single(page.GetProperty("items").EnumerateArray(), item => item.GetProperty("isActive").GetBoolean()
            && item.GetProperty("roles").EnumerateArray().Any(role => role.GetString() == "系统管理员"));
    }

    [Fact]
    public async Task Disabling_revokes_all_devices_and_deleting_preserves_only_history()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        await fixture.GrantAsync("IAM.Users");
        using var api = (await fixture.LoginAsync()).Api;
        var password = "Ab1!" + Guid.NewGuid();
        var profile = new { userName = "target", name = "张三", password };
        (await api.PostAsJsonAsync(Users, profile)).EnsureSuccessStatusCode();
        async Task<JsonElement> List() => (await api.GetFromJsonAsync<JsonElement>(Users + "?userName=target"))
            .GetProperty("items");
        var id = (await List())[0].GetProperty("id").GetGuid();
        var path = Users + "/" + id;
        await Inspection.RunAsync<IdentityFixture>(fixture.Settings, async services =>
        {
            var users = services.Users;
            Assert.True((await users.AddToRoleAsync((await users.FindByIdAsync(id.ToString()))!, "Reader")).Succeeded);
        });
        var devices = new[] { await fixture.LoginAsync("target", password), await fixture.LoginAsync("target", password) };
        foreach (var device in devices) (await device.Api.GetAsync(Users)).EnsureSuccessStatusCode();
        async Task SetActive(bool isActive) =>
            (await api.PutAsJsonAsync(path + "/active", new { isActive })).EnsureSuccessStatusCode();
        await SetActive(false);
        Assert.False((await List())[0].GetProperty("isActive").GetBoolean());
        await SetActive(false);
        await Inspection.RunAsync<AuditFixture>(fixture.Settings, async services =>
        {
            var grants = services.Authorizations;
            var count = 0;
            await foreach (var grant in grants.FindBySubjectAsync(id.ToString()))
            {
                Assert.Equal("revoked", await grants.GetStatusAsync(grant));
                count++;
            }
            Assert.Equal(2, count);
        });
        await SetActive(true);
        using var auth = fixture.Auth();
        foreach (var (device, refresh) in devices)
        {
            Assert.Equal(401, (int)(await device.GetAsync(Users)).StatusCode);
            var result = await auth.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = "iam-web", ["client_secret"] = fixture.Settings["IAM:Secret"]!,
                ["grant_type"] = "refresh_token", ["refresh_token"] = refresh
            }));
            Assert.Equal(400, (int)result.StatusCode);
            device.Dispose();
        }
        using var fresh = (await fixture.LoginAsync("target", password)).Api;
        (await api.DeleteAsync(path)).EnsureSuccessStatusCode();
        Assert.Equal(401, (int)(await fresh.GetAsync(Users)).StatusCode);
        Assert.Empty((await List()).EnumerateArray());
        await Inspection.RunAsync<AuditFixture>(fixture.Settings, async services =>
        {
            var users = services.Users;
            using var includeDeleted = services.Filter.Disable<Volo.Abp.ISoftDelete>();
            Assert.True((await users.FindByIdAsync(id.ToString()))!.IsDeleted);
            var logs = await services.Logs.GetListAsync();
            foreach (var action in new[] { "UserCreated", "UserDisabled", "UserEnabled", "UserDeleted" })
                Assert.Contains(logs, x => x.Action == action && x.UserName == "target");
        });
    }

    [Fact]
    public async Task Concurrent_users_cannot_share_a_phone_number()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var api = (await fixture.LoginAsync()).Api;
        await fixture.GrantAsync("IAM.Users");
        Task<HttpResponseMessage> Create(string userName) => api.PostAsJsonAsync(Users,
            new { userName, name = "张三", phoneNumber = "13000000000", password = "Ab1!" + Guid.NewGuid() });
        var outcomes = await Task.WhenAll(Create("first"), Create("second"));
        Assert.Equal(new[] { 204, 409 }, outcomes.Select(r => (int)r.StatusCode).Order());
    }
}
