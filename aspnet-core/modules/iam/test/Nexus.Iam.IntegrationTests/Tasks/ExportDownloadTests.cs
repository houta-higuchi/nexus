using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Volo.Abp.Authorization;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Tasks;

public sealed class ExportDownloadTests
{
    private const string Download = "Export/IAM.Product.Export/Product/Export/Download";
    private const string Path = "/api/iam/products/export?result=";

    public ExportDownloadTests()
    {
    }

    [Fact]
    public async Task Losing_export_before_dispatch_prevents_generation()
    {
        await using var shop = new ProductFixture();
        using var queue = await ProductExportQueue.StartAsync(shop);
        await shop.GrantAsync("主管", new() { [Download] = "organization" }, "Export");
        var id = await queue.SubmitAsync(["name"]);
        await shop.GrantAsync("主管", new());
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => queue.RunAsync(id));

        await shop.GrantAsync("主管", new() { [Download] = "organization" }, "Export");
        await AssertDeniedAsync(shop.Gateway, id);
    }

    [Fact]
    public async Task Revocation_after_start_allows_completion_but_not_download()
    {
        await using var shop = new ProductFixture();
        using var queue = await ProductExportQueue.StartAsync(shop);
        foreach (var role in new[] { "主管", "员工" })
            await shop.GrantAsync(role, new() { [Download] = "organization" }, "Export");
        var id = await queue.SubmitAsync(["name"], shop.First);
        await queue.RunAsync(id, async () =>
        {
            await shop.GrantAsync("主管", new());
            await shop.GrantAsync("员工", new());
        });
        await AssertDeniedAsync(shop.Gateway, id);

        foreach (var role in new[] { "主管", "员工" })
            await shop.GrantAsync(role, new() { [Download] = "organization" }, "Export");
        var file = await shop.Gateway.GetFromJsonAsync<JsonElement>(Path + id);
        Assert.True(JsonElement.DeepEquals(JsonDocument.Parse("""
            {"fields":["name"],"total":2,"items":[{"name":"A"},{"name":"D"}]}
            """).RootElement, file));
    }

    [Fact]
    public async Task An_export_is_refused_as_a_whole_if_an_organization_is_no_longer_covered()
    {
        await using var shop = new ProductFixture();
        using var queue = await ProductExportQueue.StartAsync(shop);
        foreach (var role in new[] { "主管", "员工" })
            await shop.GrantAsync(role, new() { [Download] = "organization" }, "Export");
        var id = await queue.SubmitAsync(["name"]);
        await queue.RunAsync(id);
        var file = await shop.Gateway.GetFromJsonAsync<JsonElement>(Path + id);
        Assert.Equal(4, file.GetProperty("total").GetInt32());

        await shop.GrantAsync("员工", new());
        await AssertDeniedAsync(shop.Gateway, id);
    }

    [Fact]
    public async Task A_mask_downgrade_on_one_row_blocks_the_entire_plain_file()
    {
        await using var shop = new ProductFixture();
        using var queue = await ProductExportQueue.StartAsync(shop);
        async Task GrantPhoneAsync(string role, string level)
        {
            var path = shop.Features(role);
            const string phone = Download + "/customerPhone";
            var state = await shop.Admin.GetFromJsonAsync<JsonElement>(path);
            (await shop.Admin.PutAsJsonAsync(path, new
            {
                revision = state.GetProperty("revision").GetString(), features = new[] { "Export" },
                scopes = new Dictionary<string, string> { [Download] = "organization" },
                reads = new Dictionary<string, string> { [phone] = level }, exports = new[] { phone }
            })).EnsureSuccessStatusCode();
        }
        await GrantPhoneAsync("主管", "plain");
        await GrantPhoneAsync("员工", "plain");
        var id = await queue.SubmitAsync(["customerPhone"]);
        await queue.RunAsync(id);
        var file = await shop.Gateway.GetFromJsonAsync<JsonElement>(Path + id);
        Assert.Equal("13812345678", file.GetProperty("items")[0].GetProperty("customerPhone").GetString());
        await GrantPhoneAsync("主管", "masked");
        await AssertDeniedAsync(shop.Gateway, id);

        var masked = await queue.SubmitAsync(["customerPhone"]);
        await queue.RunAsync(masked);
        await GrantPhoneAsync("主管", "plain");
        var old = await shop.Gateway.GetFromJsonAsync<JsonElement>(Path + masked);
        Assert.Equal("138****5678", old.GetProperty("items")[0].GetProperty("customerPhone").GetString());
        await shop.GrantAsync("主管", new() { [Download] = "organization" }, "Export");
        await AssertDeniedAsync(shop.Gateway, masked);
    }

    [Fact]
    public async Task Neither_a_different_exporter_nor_the_owner_without_current_membership_can_reuse_a_link()
    {
        await using var shop = new ProductFixture();
        using var queue = await ProductExportQueue.StartAsync(shop);
        var path = shop.Features("主管");
        var state = await shop.Admin.GetFromJsonAsync<JsonElement>(path);
        var condition = new { type = "and", children = new[] { new { type = "relation", name = "projectMember" } } };
        (await shop.Admin.PutAsJsonAsync(path, new
        {
            revision = state.GetProperty("revision").GetString(), features = new[] { "Export" },
            policy = new { name = "参与", version = 0, condition },
            scopes = new Dictionary<string, string> { [Download] = "policy:参与" }
        })).EnsureSuccessStatusCode();
        await shop.ChangeProjectsAsync("生产一");
        var id = await queue.SubmitAsync(["name"]);
        await queue.RunAsync(id);
        var client = shop.Gateway;
        var file = await client.GetFromJsonAsync<JsonElement>(Path + id);
        Assert.Equal("A", Assert.Single(file.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());

        var reader = client.DefaultRequestHeaders.GetValues("Cookie").Single();
        client.DefaultRequestHeaders.Remove("Cookie");
        var analyst = await shop.AnalystTicketAsync();
        client.DefaultRequestHeaders.Add("Cookie", analyst);
        await shop.GrantAsync("分析员", new() { [Download] = "all" }, "Export");
        var own = await client.GetFromJsonAsync<JsonElement>("/api/iam/products/export");
        Assert.True(own.GetProperty("total").GetInt32() > 1);
        await AssertDeniedAsync(client, id);

        client.DefaultRequestHeaders.Remove("Cookie");
        client.DefaultRequestHeaders.Add("Cookie", reader);
        shop.StopMembershipProvider();
        await AssertDeniedAsync(client, id);
    }

    private static async Task AssertDeniedAsync(HttpClient client, Guid id)
    {
        using var response = await client.GetAsync(Path + id);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("items", body);
        Assert.DoesNotContain("13812345678", body);
        Assert.DoesNotContain("138****5678", body);
    }
}
