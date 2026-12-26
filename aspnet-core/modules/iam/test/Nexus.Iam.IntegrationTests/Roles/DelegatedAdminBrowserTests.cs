using System.Text.Json;
using Microsoft.Playwright;
using Nexus.Iam.Users;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Profile;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace Nexus.Iam.IntegrationTests.Roles;

public sealed class DelegatedAdminBrowserTests
{
    public DelegatedAdminBrowserTests()
    {
    }

    [BrowserFact]
    public async Task Platform_delegates_and_factory_sees_only_allowed_people_and_choices()
    {
        await using var site = new BrowserFixture();
        await site.StartAsync(includeApi: true);
        await Inspection.RunAsync<IdentityFixture>(site.Settings, async services =>
        {
            await services.Permissions.SeedAsync("R", "系统管理员", ["IAM.Organizations"]);
            await services.Permissions.SeedAsync("R", "Reader", ["IAM.Organizations", "IAM.Users", "IAM.Roles"]);
        });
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

        foreach (var name in new[] { "北方工厂", "南方工厂" })
            await WriteAsync("POST", "organizations", new { name, kind = "工厂" });
        foreach (var userName in new[] { "factory-one", "factory-two" })
            await WriteAsync("POST", "users", new { userName, name = userName, password = "N!" + Guid.NewGuid() });
        await WriteAsync("POST", "roles", new { name = "工厂主管", permissions = Array.Empty<string>() });
        await WriteAsync("POST", "roles", new { name = "总部主管", permissions = Array.Empty<string>() });
        var api = admin.APIRequest;
        var nodes = (await (await api.GetAsync(site.Home + "api/iam/organizations")).JsonAsync())!.Value.GetProperty("items");
        var ids = nodes.EnumerateArray().Select(o => o.GetProperty("id").GetGuid()).ToArray();
        var users = (await (await api.GetAsync(site.Home + "api/iam/users")).JsonAsync())!.Value;
        var people = users.GetProperty("items").Deserialize<UserSummaryDto[]>(JsonSerializerOptions.Web)!;
        var reader = people.Single(u => u.UserName == "reader");
        Assert.True(reader.CanDelegate);
        var worker = people.Single(u => u.UserName == "factory-one");
        var member = $"organizations/members/{worker.Id}";
        await WriteAsync("PUT", member, new { organizationIds = ids, primaryId = ids[0], version = 0 });
        await page.GetByText("用户管理").First.ClickAsync();
        await page.Locator("tr").Filter(new() { HasText = "reader" }).GetByText("管理委派").ClickAsync();
        var dialog = page.GetByRole(AriaRole.Dialog);
        async Task ChooseAsync(int index, string name)
        {
            var field = dialog.GetByRole(AriaRole.Combobox).Nth(index);
            await field.ClickAsync();
            await page.Locator(".ant-select-dropdown:visible").GetByTitle(name, new() { Exact = true }).ClickAsync();
            await dialog.GetByText("管理委派 · reader").ClickAsync();
        }
        await ChooseAsync(0, "factory-one");
        await ChooseAsync(1, "北方工厂");
        await ChooseAsync(3, "工厂主管");
        var response = await page.RunAndWaitForResponseAsync(
            () => dialog.GetByRole(AriaRole.Button,
                new() { NameRegex = new System.Text.RegularExpressions.Regex(@"保\s*存") }).ClickAsync(),
            r => r.Url.Contains("delegations/" + reader.Id) && r.Request.Method == "PUT");
        Assert.Equal(204, response.Status);

        var manager = await ProfileTests.EnterAsync(site);
        manager.SetDefaultTimeout(60000);
        await manager.GetByText("用户管理").First.ClickAsync();
        var row = manager.Locator("tr").Filter(new() { HasText = "factory-one" });
        await row.GetByText("组织角色").ClickAsync();
        await Expect(manager.GetByText("factory-two")).ToHaveCountAsync(0);
        await Expect(row.GetByText("分配角色")).ToHaveCountAsync(0);
        await Expect(row.GetByText("管理委派")).ToHaveCountAsync(0);
        var editor = manager.GetByRole(AriaRole.Dialog);
        await editor.GetByRole(AriaRole.Combobox).First.ClickAsync();
        await manager.GetByTitle("北方工厂", new() { Exact = true }).WaitForAsync();
        await Expect(manager.GetByTitle("南方工厂", new() { Exact = true })).ToHaveCountAsync(0);
        await manager.GetByTitle("北方工厂", new() { Exact = true }).ClickAsync();
        await editor.GetByRole(AriaRole.Combobox).Nth(1).ClickAsync();
        await manager.GetByTitle("工厂主管", new() { Exact = true }).WaitForAsync();
        await Expect(manager.GetByTitle("总部主管", new() { Exact = true })).ToHaveCountAsync(0);
        await manager.GetByTitle("工厂主管", new() { Exact = true }).ClickAsync();
        await editor.GetByPlaceholder("分配原因").FillAsync("一厂代授");
        var grant = await manager.RunAndWaitForResponseAsync(
            () => editor.GetByRole(AriaRole.Button,
                new() { NameRegex = new System.Text.RegularExpressions.Regex(@"确\s*认") }).ClickAsync(),
            r => r.Url.Contains(member + "/roles") && r.Request.Method == "POST");
        Assert.Equal(204, grant.Status);
        var history = (await (await api.GetAsync(site.Home + "api/iam/" + member + "/roles/history")).JsonAsync())!.Value;
        Assert.Equal(reader.Id, history.GetProperty("items")[0].GetProperty("grantedBy").GetGuid());
    }
}
