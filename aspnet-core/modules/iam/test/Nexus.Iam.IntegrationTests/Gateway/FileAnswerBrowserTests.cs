using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FileAnswerBrowserTests
{
    public FileAnswerBrowserTests()
    {
    }

    [AiBrowserFact]
    public async Task Selected_version_answers_publish_only_verified_facts_and_original_line_numbers()
    {
        await using var site = new AiBrowserFixture("Assistant", "FileQa");
        await site.StartAnswerAsync();
        await using var context = await site.NewContextAsync();
        var page = await site.LoginToIamAsync(context, "bob");
        var list = await page.RunAndWaitForResponseAsync(
            () => page.GotoAsync(site.FileHome + "#/file-qa"), site.FileHome + "api/file/qa/files");
        var version = (await list.JsonAsync())!.Value.GetProperty("items")[0].GetProperty("versionId").GetString()!;
        var selected = page.Locator("article").Filter(new() { HasText = "sample.txt · V3" });
        await selected.Locator("button.ant-btn-primary").ClickAsync();
        await page.WaitForURLAsync(site.Home + "?fileConversation=*");
        var conversation = "/api/ai/file-qa/conversations/" + page.Url.Split('=').Last();
        var input = page.GetByLabel("输入问题");
        await page.GetByRole(AriaRole.Region, new() { Name = "仅选中资料" }).WaitForAsync();
        Assert.True(await input.IsVisibleAsync(), "获准的文件问答应允许提问");
        await AttachmentBrowserTests.AssertClosedAsync(page);
        await input.FillAsync("E001 的温度上限是多少？");
        var reply = await page.RunAndWaitForResponseAsync(() => input.PressAsync("Enter"),
            r => r.Url.EndsWith("/messages", StringComparison.Ordinal));
        Assert.Equal(202, reply.Status);
        var run = "/api/ai/file-qa/runs/" + (await reply.JsonAsync())!.Value.GetProperty("runId").GetString();
        async Task<string> ReadAsync(string path) => await page.EvaluateAsync<string>("""
            async path => {
                const response = await fetch(path);
                if (!response.ok) throw Error(path + ' ' + response.status);
                return await response.text();
            }
            """, path);
        var snapshot = await ReadAsync(run);
        var frames = await ReadAsync(run + "/events");
        Assert.Contains("event: answer", frames);
        Assert.Contains("event: terminal", frames);
        foreach (var output in new[] { snapshot, frames, await ReadAsync(conversation) })
        {
            Assert.Contains("75℃", output);
            Assert.DoesNotContain("65℃", output);
            Assert.DoesNotContain("85℃", output);
            Assert.DoesNotContain("上限为 75℃。", output);
            Assert.DoesNotContain("内部手册", output);
        }
        var id = JsonSerializer.Deserialize<JsonElement>(snapshot).GetProperty("segments")[0].GetProperty("evidenceIds")[0].GetString();
        var evidence = JsonSerializer.Deserialize<JsonElement>(await ReadAsync(run + "/evidence/" + id));
        Assert.Equal(version, evidence.GetProperty("source").GetProperty("versionId").GetString());
        Assert.Equal(4, evidence.GetProperty("locator").GetProperty("first").GetInt32());
        Assert.Equal(4, evidence.GetProperty("locator").GetProperty("last").GetInt32());
        Assert.False(evidence.TryGetProperty("excerpt", out _));
        Assert.False(evidence.TryGetProperty("preview", out _));
        await page.GetByText("第 4 行", new() { Exact = false }).First.WaitForAsync();
        var model = site.ModelInput;
        Assert.Contains("75℃", model);
        Assert.DoesNotContain("65℃", model);
        Assert.DoesNotContain("85℃", model);
        Assert.DoesNotContain("内部手册", model);
        Assert.Contains(version, model);
        Assert.Equal(200, await site.DirectAsync(run));
        var replay = await page.EvaluateAsync<string>("""
            async path => (await fetch(path, {headers:{'Last-Event-ID':'1'}})).text()
            """, run + "/events");
        Assert.DoesNotContain("75℃", replay);
        Assert.Contains("event: terminal", replay);
        await site.PublishNextAsync();
        await page.ReloadAsync();
        await page.GetByText("第 4 行", new() { Exact = false }).First.WaitForAsync();
        await input.FillAsync("E001 的事故原因是什么？");
        await input.PressAsync("Enter");
        await page.GetByText("证据不足", new() { Exact = false }).First.WaitForAsync();
        Assert.Equal(model, site.ModelInput);
        var history = JsonSerializer.Deserialize<JsonElement>(await ReadAsync(conversation));
        var turns = history.GetProperty("turns");
        Assert.Equal(2, turns.GetArrayLength());
        Assert.Equal(turns[0].GetProperty("outputMessageId").GetString(), turns[1].GetProperty("parentMessageId").GetString());
        Assert.All(turns.EnumerateArray(), turn =>
            Assert.Equal(version, turn.GetProperty("scope").GetProperty("files")[0].GetProperty("versionId").GetString()));

        var messages = conversation + "/messages";
        var body = JsonNode.Parse(reply.Request.PostData!)!;
        async Task<JsonElement> PostAsync(JsonNode payload) => await page.EvaluateAsync<JsonElement>("""
            async ([url,body]) => {
                const response = await fetch(url, {method:'POST',headers:{'X-Nexus-CSRF':'1','Content-Type':'application/json'},body});
                return {status:response.status, run:response.ok ? (await response.json()).runId : null};
            }
            """, new object[] { messages, payload.ToJsonString() });
        Assert.Equal(run.Split('/').Last(), (await PostAsync(body)).GetProperty("run").GetString());
        body["text"] = "E001 上限";
        Assert.Equal(409, (await PostAsync(body)).GetProperty("status").GetInt32());
        await page.GetByText("附件上传暂未开放").WaitForAsync();
        Assert.Equal(0, await page.Locator("input[type=file]").CountAsync());
        foreach (var key in new[] { "tools", "memory", "attachments", "parentMessageId", "editMessageId", "version" })
        {
            var forged = body.DeepClone();
            forged["requestId"] = Guid.NewGuid();
            if (key == "version") forged["scope"]!["files"]![0]!["versionId"] = Guid.NewGuid();
            else if (key == "attachments") forged[key] = new JsonArray(new JsonObject
            {
                ["fileId"] = Guid.NewGuid(), ["versionId"] = Guid.NewGuid()
            });
            else forged[key] = Guid.NewGuid();
            Assert.Equal(400, (await PostAsync(forged)).GetProperty("status").GetInt32());
            Assert.Equal(400, await site.DirectPostAsync(messages, JsonSerializer.SerializeToElement(forged)));
        }
        Assert.Equal(model, site.ModelInput);
        async Task<int> StatusAsync(IPage tab, string path) =>
            await tab.EvaluateAsync<int>("async path => (await fetch(path)).status", path);
        foreach (var suffix in new[] { "preview", "download" })
            Assert.Contains(await StatusAsync(page, run + "/evidence/" + id + "/" + suffix), new[] { 403, 404 });
        await using var other = await site.NewContextAsync();
        var alice = await site.LoginAsync(other, "alice");
        const string profile = "async () => (await (await fetch('/bff/user')).json()).username";
        Assert.Equal("bob", await page.EvaluateAsync<string>(profile));
        Assert.Equal("alice", await alice.EvaluateAsync<string>(profile));
        await alice.GotoAsync(site.FileHome + "#/file-qa");
        await alice.Locator("article").Filter(new() { HasText = "sample.txt · V4" }).Locator("button.ant-btn-primary").ClickAsync();
        await alice.WaitForURLAsync(site.Home + "?fileConversation=*");
        await alice.GetByLabel("输入问题").WaitForAsync();
        Assert.Equal("alice", await alice.EvaluateAsync<string>(profile));
        Assert.Equal(200, await StatusAsync(alice, "/api/ai/file-qa/conversations/" + alice.Url.Split('=').Last()));
        foreach (var path in new[] { conversation, run, run + "/events", run + "/evidence/" + id })
        {
            var denied = await alice.EvaluateAsync<JsonElement>("""
                async path => {
                    const response = await fetch(path);
                    return {status:response.status,body:await response.text()};
                }
                """, path);
            Assert.Equal(404, denied.GetProperty("status").GetInt32());
            var hidden = denied.GetProperty("body").GetString();
            Assert.DoesNotContain("75℃", hidden);
            Assert.DoesNotContain("sample.txt", hidden);
            Assert.DoesNotContain(version, hidden);
        }

        foreach (var fault in new[] { id!, "unknown", "wrong-value", "wrong-unit" })
        {
            site.InjectModelFault(fault);
            body["requestId"] = Guid.NewGuid();
            var submitted = await PostAsync(body);
            Assert.Equal(202, submitted.GetProperty("status").GetInt32());
            var bad = "/api/ai/file-qa/runs/" + submitted.GetProperty("run").GetString();
            foreach (var path in new[] { bad, bad + "/events", conversation })
            {
                var data = await ReadAsync(path);
                Assert.DoesNotContain("85℃", data);
                Assert.DoesNotContain("℉", data);
                Assert.Contains("证据不足", data);
                if (path != conversation) Assert.DoesNotContain("75℃", data);
            }
            Assert.Equal(404, await StatusAsync(page, bad + "/evidence/" + id));
        }
        site.InjectModelFault("");
        await VerifyMultiVersionAsync(page, site, turns[0].GetProperty("outputMessageId").GetString()!);
        var captured = site.ModelInput;
        site.InjectModelFault("external");
        body["requestId"] = Guid.NewGuid();
        Assert.Equal(503, (await PostAsync(body)).GetProperty("status").GetInt32());
        site.InjectModelFault("");
        await site.RevokeAskAsync();
        var arrivals = site.Count(messages);
        Assert.Equal(403, (await PostAsync(body)).GetProperty("status").GetInt32());
        Assert.Equal(arrivals, site.Count(messages));
        Assert.Equal(403, await site.DirectPostAsync(messages, JsonSerializer.SerializeToElement(body)));
        // The preceding cross-user probe captured Alice's credentials for this route.
        // Establish the original user's direct read immediately before revoking online access.
        Assert.Equal(200, await StatusAsync(page, run));
        Assert.Equal(200, await site.DirectAsync(run));
        await site.RevokeLaunchAsync();
        Assert.Equal(403, await site.DirectAsync(run));
        Assert.Equal(403, await StatusAsync(page, run + "/events"));
        Assert.Equal(captured, site.ModelInput);
    }

    private static async Task VerifyMultiVersionAsync(IPage page, AiBrowserFixture site, string originalAnswer)
    {
        await page.SetViewportSizeAsync(390, 844);
        await page.GotoAsync(site.FileHome + "#/file-qa");
        ILocator Row(int number) => page.Locator("article").Filter(new() { HasText = "sample.txt · V" + number });
        await Row(4).GetByRole(AriaRole.Button, new() { Name = "版本详情" }).ClickAsync();
        foreach (var n in new[] { 3, 2 })
            await Row(n).GetByRole(AriaRole.Button, new() { Name = "加入选择" }).ClickAsync();
        await page.GetByRole(AriaRole.Region, new() { Name = "已选资料" }).Locator("button.ant-btn-primary").ClickAsync();
        await page.WaitForURLAsync(site.Home + "?fileConversation=*");
        var messages = "/api/ai/file-qa/conversations/" + page.Url.Split('=').Last() + "/messages";
        var input = page.GetByLabel("输入问题");
        var expected = new[] { "sample.txt · V3", "sample.txt · V2" };
        var scope = page.GetByRole(AriaRole.Region, new() { Name = "仅选中资料" });
        async Task<JsonNode> AskAsync(string text)
        {
            await input.FillAsync(text);
            var response = await page.RunAndWaitForResponseAsync(() => input.PressAsync("Enter"),
                r => r.Url.EndsWith(messages, StringComparison.Ordinal));
            Assert.Equal(202, response.Status);
            var answer = page.Locator("#message-" + (await response.JsonAsync())!.Value.GetProperty("runId").GetString());
            foreach (var title in expected)
                await answer.GetByText(title + " · 第 4 行").WaitForAsync();
            Assert.Contains("75℃", await answer.InnerTextAsync());
            Assert.Contains("65℃", await answer.InnerTextAsync());
            return JsonNode.Parse(response.Request.PostData!)!;
        }
        var first = await AskAsync("E001 上限");
        await page.ReloadAsync();
        await scope.WaitForAsync();
        Assert.Equal(expected, await scope.Locator("span").AllTextContentsAsync());
        var second = await AskAsync("核对 E001 的温度上限");
        await page.GetByRole(AriaRole.Button, new() { Name = "编辑提问" }).Last.ClickAsync();
        var edited = await AskAsync("再查 E001 的阈值");
        Assert.True(JsonNode.DeepEquals(first["scope"], second["scope"]));
        Assert.True(JsonNode.DeepEquals(first["scope"], edited["scope"]));
        Assert.NotNull(edited["editMessageId"]);
        Assert.NotNull(second["parentMessageId"]);
        Assert.True(JsonNode.DeepEquals(second["parentMessageId"], edited["parentMessageId"]));
        edited["requestId"] = Guid.NewGuid();
        edited["parentMessageId"] = originalAnswer;
        Assert.Equal(400, await site.DirectPostAsync(messages, JsonSerializer.SerializeToElement(edited)));
        edited["parentMessageId"] = second["parentMessageId"]!.DeepClone();
        var files = edited["scope"]!["files"]!.AsArray();
        edited["scope"]!["files"] = new JsonArray(files[1]!.DeepClone(), files[0]!.DeepClone());
        Assert.Equal(400, await site.DirectPostAsync(messages, JsonSerializer.SerializeToElement(edited)));
    }
}
