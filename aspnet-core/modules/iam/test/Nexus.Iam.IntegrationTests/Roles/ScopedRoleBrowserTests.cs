using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Profile;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace Nexus.Iam.IntegrationTests.Roles;

public sealed class ScopedRoleBrowserTests
{
    public ScopedRoleBrowserTests()
    {
    }

    [BrowserFact]
    public async Task Grant_switch_and_revoke_in_two_browser_sessions_through_the_gateway()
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

        await page.GetByText("用户管理").First.ClickAsync();
        var row = page.Locator("tr").Filter(new() { HasText = "reader" });
        var open = row.GetByText("组织角色");
        await Expect(open).ToBeVisibleAsync(new() { Timeout = 30000 });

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
        var api = admin.APIRequest;
        var nodes = (await (await api.GetAsync(site.Home + "api/iam/organizations")).JsonAsync())!.Value.GetProperty("items");
        var ids = nodes.EnumerateArray().Select(o => o.GetProperty("id").GetGuid()).ToArray();
        var users = (await (await api.GetAsync(site.Home + "api/iam/users?userName=reader")).JsonAsync())!.Value;
        var userId = users.GetProperty("items")[0].GetProperty("id").GetGuid();
        var member = $"organizations/members/{userId}";
        await WriteAsync("PUT", member, new { organizationIds = ids, primaryId = ids[0], version = 0 });
        await WriteAsync("POST", "roles", new { name = "工厂主管", permissions = new[] { "IAM.Audit" } });

        await open.ClickAsync();
        var dialog = page.GetByRole(AriaRole.Dialog);
        async Task ChooseAsync(int index, string name)
        {
            var field = dialog.GetByRole(AriaRole.Combobox).Nth(index);
            await field.ClickAsync();
            await field.FillAsync(name);
            await field.PressAsync("Enter");
        }
        async Task ConfirmAsync(string method)
        {
            var response = await page.RunAndWaitForResponseAsync(
                () => dialog.GetByRole(AriaRole.Button,
                    new() { NameRegex = new System.Text.RegularExpressions.Regex(@"确\s*认") }).ClickAsync(),
                r => r.Url.Contains(member + "/roles") && r.Request.Method == method);
            Assert.Equal(204, response.Status);
            await Expect(dialog).ToHaveCountAsync(0, new() { Timeout = 30000 });
        }
        await ChooseAsync(0, "北方工厂");
        await ChooseAsync(1, "工厂主管");
        await dialog.GetByPlaceholder("分配原因").FillAsync("试生产");
        await ConfirmAsync("POST");

        var employee = await ProfileTests.EnterAsync(site);
        await employee.GetByText("我的权限").First.ClickAsync();
        var scope = employee.Locator("tr").Filter(new() { HasText = "IAM.Audit" });
        await Expect(scope).ToContainTextAsync("北方工厂", new() { Timeout = 30000 });
        await employee.GetByRole(AriaRole.Button, new() { Name = "南方工厂" }).ClickAsync();
        await Expect(employee.Locator("tr").Filter(new() { HasText = "IAM.Access" }))
            .ToContainTextAsync("南方工厂", new() { Timeout = 30000 });
        await Expect(scope).ToHaveCountAsync(0);

        await open.ClickAsync();
        await dialog.GetByText("撤销分配").ClickAsync();
        await ConfirmAsync("DELETE");
        await employee.ReloadAsync();
        await Expect(employee.GetByText("IAM.Access")).ToBeVisibleAsync(new() { Timeout = 30000 });
        await Expect(scope).ToHaveCountAsync(0);
        await open.ClickAsync();
        await Expect(dialog.GetByText("永久分配 · 已撤销")).ToBeVisibleAsync();
        await ChooseAsync(0, "南方工厂");
        await ChooseAsync(1, "工厂主管");
        await dialog.GetByRole(AriaRole.Switch).ClickAsync();
        var dates = dialog.Locator("input[type=datetime-local]");
        var today = await page.EvaluateAsync<string>("new Date().toLocaleDateString('sv-SE')");
        await dates.First.FillAsync(today + "T00:00");
        var tomorrow = await page.EvaluateAsync<string>("new Date(Date.now()+86400000).toLocaleDateString('sv-SE')");
        await dates.Last.FillAsync(tomorrow + "T23:59");
        await dialog.GetByPlaceholder("分配原因").FillAsync("临时代理");
        await ConfirmAsync("POST");
        await employee.ReloadAsync();
        await Expect(scope).ToContainTextAsync("南方工厂", new() { Timeout = 30000 });
        await open.ClickAsync();
        await Expect(dialog.GetByText("临时代理 · 生效中")).ToBeVisibleAsync();
        await dialog.GetByText("撤销分配").ClickAsync();
        await ConfirmAsync("DELETE");
        await employee.ReloadAsync();
        await Expect(employee.GetByText("IAM.Access")).ToBeVisibleAsync(new() { Timeout = 30000 });
        await Expect(scope).ToHaveCountAsync(0);

        var audit = (await (await api.GetAsync(site.Home + "api/iam/audit")).JsonAsync())!.Value;
        var events = audit.EnumerateArray().Where(e => e.GetProperty("target").GetString() == userId.ToString())
            .Select(e => e.GetProperty("action").GetString()).ToArray();
        Assert.Contains("ScopedRoleGranted", events);
        Assert.Contains("ScopedRoleRevoked", events);
    }
}
