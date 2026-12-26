using System.Text.Json;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Profile;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace Nexus.Iam.IntegrationTests.Organizations;

public sealed class PositionBrowserTests
{
    public PositionBrowserTests()
    {
    }

    [BrowserFact]
    public async Task Transfer_keeps_the_other_post_and_global_access_and_records_previous_ownership()
    {
        await using var site = new BrowserFixture();
        await site.StartAsync(includeApi: true);
        await Inspection.RunAsync<IdentityFixture>(site.Settings, services =>
            services.Permissions.SeedAsync("R", "系统管理员", ["IAM.Organizations"]));
        await using var admin = await site.NewContextAsync();
        var page = await admin.NewPageAsync();
        page.SetDefaultTimeout(60000);
        await page.GotoAsync(site.Home);
        await page.GetByLabel("用户名").FillAsync("admin");
        await page.Locator("#password").FillAsync(site.Settings["AdminPassword"]!);
        await page.Locator("#password").PressAsync("Enter");
        var replacement = "Z!" + Guid.NewGuid();
        await page.GetByLabel("新密码").FillAsync(replacement);
        await page.GetByLabel("新密码").PressAsync("Enter");
        await page.WaitForURLAsync(site.Home + "#/workspace");

        async Task WriteAsync(string method, string path, object body)
        {
            var status = await page.EvaluateAsync<int>("""
                async ({method, path, body}) => (await fetch('/api/iam/' + path, {
                    method, headers: {'Content-Type':'application/json', 'X-Nexus-CSRF':'1'},
                    body: JSON.stringify(body)
                })).status
                """, new { method, path, body });
            Assert.Equal(204, status);
        }

        async Task<JsonElement> ReadAsync(string path)
        {
            var response = await admin.APIRequest.GetAsync(site.Home + "api/iam/" + path);
            Assert.Equal(200, response.Status);
            return (await response.JsonAsync())!.Value;
        }

        foreach (var name in new[] { "北方工厂", "南方工厂", "西方工厂" })
            await WriteAsync("POST", "organizations", new { name, kind = "工厂" });
        foreach (var (name, feature) in new[] { ("检查员", "IAM.Audit"), ("文员", "IAM.Users"), ("运维员", "IAM.Sessions") })
            await WriteAsync("POST", "roles", new { name, permissions = new[] { feature } });
        var orgs = (await ReadAsync("organizations")).GetProperty("items");
        var roles = await ReadAsync("roles");
        Guid Id(JsonElement rows, string name) => rows.EnumerateArray()
            .Single(item => item.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
        const string posts = "organizations/positions";
        var first = Id(orgs, "北方工厂");
        var next = Id(orgs, "南方工厂");
        var second = Id(orgs, "西方工厂");
        await WriteAsync("POST", posts, new { name = "检查岗", organizationId = first, roleIds = new[] { Id(roles, "检查员") } });
        await WriteAsync("POST", posts, new { name = "文书岗", organizationId = second, roleIds = new[] { Id(roles, "文员") } });
        var positions = (await ReadAsync(posts)).GetProperty("items");
        var oldPost = Id(positions, "检查岗");
        var retained = Id(positions, "文书岗");
        var users = await ReadAsync("users?userName=reader");
        var user = users.GetProperty("items")[0].GetProperty("id").GetGuid();
        var member = $"organizations/members/{user}";
        await WriteAsync("PUT", member + "/transfer", new
        {
            membership = new { version = 0, primaryId = first, organizationIds = new[] { first, second } },
            positionIds = new[] { oldPost, retained }
        });

        var employee = await ProfileTests.EnterAsync(site);
        await employee.GetByText("我的权限").First.ClickAsync();
        ILocator Grant(string feature) => employee.Locator("tr").Filter(new() { HasText = feature });
        await Expect(Grant("IAM.Audit")).ToContainTextAsync("北方工厂", new() { Timeout = 30000 });

        await page.GetByText("组织管理").First.ClickAsync();
        await Expect(page.GetByText("岗位管理")).ToBeVisibleAsync(new() { Timeout = 15000 });
        await page.GetByText("岗位管理").ClickAsync();
        await page.GetByText("新增岗位").ClickAsync();
        var dialog = page.GetByRole(AriaRole.Dialog);
        async Task ChooseAsync(int index, string name)
        {
            var field = dialog.GetByRole(AriaRole.Combobox).Nth(index);
            await dialog.Locator(".ant-select-selector").Nth(index).ClickAsync();
            await field.FillAsync(name);
            await field.PressAsync("Enter");
            await field.PressAsync("Tab");
        }
        async Task SaveAsync(string path)
        {
            var response = await page.RunAndWaitForResponseAsync(
                () => dialog.GetByRole(AriaRole.Button,
                    new() { NameRegex = new System.Text.RegularExpressions.Regex(@"保\s*存") }).ClickAsync(),
                r => r.Url.EndsWith(path, StringComparison.Ordinal) && r.Request.Method != "GET");
            Assert.Equal(204, response.Status);
            await Expect(dialog).ToHaveCountAsync(0, new() { Timeout = 30000 });
        }
        await dialog.GetByPlaceholder("岗位名称").FillAsync("运维岗");
        await ChooseAsync(0, "南方工厂");
        await ChooseAsync(1, "运维员");
        await SaveAsync(posts);
        await Expect(page.Locator("tr").Filter(new() { HasText = "运维岗" })).ToContainTextAsync("运维员");
        var added = Id((await ReadAsync(posts)).GetProperty("items"), "运维岗");

        await page.GetByText("用户管理").First.ClickAsync();
        await page.Locator("tr").Filter(new() { HasText = "reader" }).GetByText("组织任职").ClickAsync();
        await ChooseAsync(0, "南方工厂");
        await dialog.Locator(".ant-select-selection-item").Filter(new() { HasText = "检查岗" })
            .Locator(".ant-select-selection-item-remove").ClickAsync();
        await ChooseAsync(2, "运维岗");
        await SaveAsync(member + "/transfer");
        await employee.ReloadAsync();
        await Expect(Grant("IAM.Sessions")).ToContainTextAsync("南方工厂", new() { Timeout = 30000 });
        await Expect(Grant("IAM.Audit")).ToHaveCountAsync(0);
        await Expect(Grant("IAM.Users")).ToContainTextAsync("西方工厂");
        await Expect(Grant("IAM.Access")).ToContainTextAsync("全局");
        var current = await ReadAsync(member);
        Assert.Equal(next, current.GetProperty("primaryId").GetGuid());
        Assert.Equal(new[] { retained, added }.Order(), current.GetProperty("positionIds").Deserialize<Guid[]>()!.Order());
        Assert.Contains((await ReadAsync("audit")).EnumerateArray(), row =>
            row.GetProperty("action").GetString() == "UserMembershipChanged" &&
            row.GetProperty("target").GetString() == user.ToString() &&
            row.GetProperty("before").GetString()!.Contains(first.ToString()) &&
            row.GetProperty("before").GetString()!.Contains(oldPost.ToString()) &&
            row.GetProperty("after").GetString()!.Contains(added.ToString()));
    }
}
