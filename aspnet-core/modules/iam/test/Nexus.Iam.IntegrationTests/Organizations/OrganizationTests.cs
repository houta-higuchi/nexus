using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Organizations;

public sealed class OrganizationTests
{
    private const string Path = "/api/iam/organizations";

    public OrganizationTests()
    {
    }

    [Fact]
    public async Task Explicit_grant_allows_creation_and_concurrent_moves_can_never_introduce_a_cycle()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var api = (await fixture.LoginAsync()).Api;
        await fixture.GrantAsync("IAM.Roles", "IAM.Users");
        Assert.Equal(HttpStatusCode.Forbidden, (await api.GetAsync(Path)).StatusCode);
        (await api.PostAsJsonAsync("/api/iam/roles",
            new { name = "组织管理员", permissions = new[] { "IAM.Access", "IAM.Organizations" } })).EnsureSuccessStatusCode();
        await fixture.GrantAsync("IAM.Organizations");
        using var replica = await fixture.ReplicaAsync(api);
        foreach (var name in new[] { "一厂", "二厂" })
            (await api.PostAsJsonAsync(Path, new { name, kind = "工厂" })).EnsureSuccessStatusCode();
        var page = await replica.GetFromJsonAsync<JsonElement>(Path + "?page=2&pageSize=1");
        Assert.Equal(2, page.GetProperty("total").GetInt32());
        Assert.Single(page.GetProperty("items").EnumerateArray());
        var nodes = (await replica.GetFromJsonAsync<JsonElement>(Path)).GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(2, nodes!.Length);
        var first = nodes[0].GetProperty("id").GetGuid();
        var second = nodes[1].GetProperty("id").GetGuid();

        var moves = await Task.WhenAll(
            api.PutAsJsonAsync($"{Path}/{first}/parent", new { parentId = second, version = 1 }),
            replica.PutAsJsonAsync($"{Path}/{second}/parent", new { parentId = first, version = 1 }));
        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.Conflict], moves.Select(r => r.StatusCode).Order());
        var tree = (await api.GetFromJsonAsync<JsonElement>(Path)).GetProperty("items").EnumerateArray().ToArray();
        var root = Assert.Single(tree!, row => row.GetProperty("parentId").ValueKind == JsonValueKind.Null);
        var child = Assert.Single(tree!, row => row.GetProperty("version").GetInt32() == 2);
        Assert.Equal(root.GetProperty("id").GetGuid(), child.GetProperty("parentId").GetGuid());
    }
}
