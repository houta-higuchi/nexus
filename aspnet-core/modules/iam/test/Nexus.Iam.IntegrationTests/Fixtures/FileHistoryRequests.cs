using System.Text.Json;
using Microsoft.Playwright;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

// Always use browser fetch so gateway denials are observed with the signed-in session.
internal static class FileHistoryRequests
{
    public static async Task<string> FetchAsync(IPage page, string path, int expected = 200,
        string after = "0", string? command = null)
    {
        var result = await page.EvaluateAsync<JsonElement>("""
            async ([path, after, command]) => {
                const options = command ? {
                    method:'POST', headers:{'Content-Type':'application/json','X-Nexus-CSRF':'1'},
                    body: command
                } : path.endsWith('/events') ? {headers:{'Last-Event-ID':after}} : {};
                const response = await fetch(path, {redirect:'manual', ...options});
                if (response.headers.has('location') || response.headers.has('content-disposition')) throw Error('unexpected header');
                return {status:response.status, body:await response.text()};
            }
            """, new object?[] { path, after, command });
        var status = result.GetProperty("status").GetInt32();
        Assert.True(status == expected, $"{path}: expected {expected}, got {status}");
        var body = result.GetProperty("body").GetString()!;
        if (expected >= 400) Assert.DoesNotContain("://", body);
        return body;
    }

    public static async Task<string> AskAsync(AiBrowserFixture site, IPage page, string label, string question)
    {
        await page.GotoAsync(site.FileHome + "#/file-qa");
        await page.Locator("article").Filter(new() { HasText = label }).Locator("button.ant-btn-primary").ClickAsync();
        await page.WaitForURLAsync(site.Home + "?fileConversation=*");
        var input = page.GetByLabel("输入问题");
        await input.FillAsync(question);
        var reply = await page.RunAndWaitForResponseAsync(() => input.PressAsync("Enter"),
            r => r.Url.EndsWith("/messages", StringComparison.Ordinal));
        Assert.Equal(202, reply.Status);
        await page.Locator("article .location").First.WaitForAsync();
        return new Uri(reply.Url).AbsolutePath[..^9];
    }
}
