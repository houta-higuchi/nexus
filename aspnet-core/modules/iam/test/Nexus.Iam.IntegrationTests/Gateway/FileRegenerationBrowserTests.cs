using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FileRegenerationBrowserTests
{
    [AiBrowserFact]
    public async Task Original_and_regenerated_answers_keep_independent_evidence_at_the_same_position()
    {
        await using var site = new AiBrowserFixture("Assistant", "FileQa");
        await site.StartDerivationAsync();
        await using var context = await site.NewContextAsync();
        var page = await site.LoginToIamAsync(context, "bob");
        await page.GotoAsync(site.FileHome + "#/file-qa");
        await page.Locator("article").Filter(new() { HasText = "sample.txt · V3" }).Locator("button.ant-btn-primary").ClickAsync();
        await page.WaitForURLAsync(site.Home + "?fileConversation=*");
        var conversation = "/api/ai/file-qa/conversations/" + page.Url.Split('=').Last();
        var input = page.GetByLabel("输入问题");
        await input.FillAsync("E001 的温度上限是多少？");
        await input.PressAsync("Enter");
        await page.GetByText("第 4 行", new() { Exact = false }).First.WaitForAsync();
        await site.PublishNextAsync();
        var before = site.Decisions();
        Assert.Contains("FileRead.Content", before);
        Assert.Contains("FileQa.Retrieve", before);
        Assert.Contains("FileQa.Tool", before);
        var button = page.GetByRole(AriaRole.Button, new() { Name = "重新生成" });
        Assert.True(await button.IsVisibleAsync());
        var response = await page.RunAndWaitForResponseAsync(() => button.ClickAsync(),
            r => r.Url.EndsWith(conversation + "/messages", StringComparison.Ordinal));
        Assert.Equal(202, response.Status);
        var branch = page.GetByLabel("会话分支");
        await branch.WaitForAsync();
        await page.GetByText("第 4 行", new() { Exact = false }).First.WaitForAsync();
        var checkedOperations = site.Decisions().Skip(before.Length).ToArray();
        Assert.Contains("FileRead.Check", checkedOperations);
        Assert.Contains("FileQa.Regenerate", checkedOperations);
        Assert.Single(checkedOperations, operation => operation == "FileQa.Model");
        Assert.DoesNotContain(checkedOperations, operation =>
            operation is "FileRead.Content" or "FileQa.Retrieve" or "FileQa.Tool" or "FileQa.Parse" or "FileQa.Run");
        await site.AssertDerivationAuditAsync("ApiAllowed");
        await page.ReloadAsync();
        await branch.WaitForAsync();
        async Task<JsonElement> ReadAsync(string url) => await page.EvaluateAsync<JsonElement>("""
            async url => {
                const response = await fetch(url);
                if (!response.ok) throw Error(url + ' ' + response.status);
                return response.json();
            }
            """, url);
        var view = await ReadAsync(conversation);
        var selected = view.GetProperty("launchFiles")[0];
        Assert.Equal(3, selected.GetProperty("version").GetInt32());
        var turns = view.GetProperty("turns");
        Assert.Equal(2, turns.GetArrayLength());
        Assert.NotEqual(turns[0].GetProperty("runId").GetGuid(), turns[1].GetProperty("runId").GetGuid());
        Assert.Equal(turns[0].GetProperty("inputMessageId").GetGuid(), turns[1].GetProperty("inputMessageId").GetGuid());
        var originalCalls = site.ModelInput;
        var model = originalCalls.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, model.Length);
        var ids = new HashSet<string>();
        for (var i = 0; i < 2; ++i)
        {
            var run = turns[i].GetProperty("runId").GetString()!;
            var segment = turns[i].GetProperty("segments")[0];
            Assert.Contains("E001 上限为 75℃。", segment.GetProperty("text").GetString());
            var evidence = segment.GetProperty("evidenceIds")[0].GetString()!;
            Assert.True(ids.Add(evidence));
            Assert.Contains(evidence, model[i]);
            Assert.DoesNotContain("的温度上限是 75", model[i]);
            var location = await ReadAsync("/api/ai/file-qa/runs/" + run + "/evidence/" + evidence);
            Assert.Equal(selected.GetProperty("versionId").GetGuid(), location.GetProperty("source").GetProperty("versionId").GetGuid());
            Assert.Equal(4, location.GetProperty("locator").GetProperty("first").GetInt32());
            await branch.SelectOptionAsync(new SelectOptionValue { Index = i });
            await page.Locator("#message-" + run).GetByText("第 4 行", new() { Exact = false }).First.WaitForAsync();
        }
        var messages = conversation + "/messages";
        var original = turns[0].GetProperty("outputMessageId").GetGuid();
        var request = JsonNode.Parse(response.Request.PostData!)!;
        Assert.Equal(original, request["parentMessageId"]!.GetValue<Guid>());
        var retry = await PostAsync(page, messages, request);
        Assert.Equal(202, retry.GetProperty("status").GetInt32());
        Assert.Equal(turns[1].GetProperty("runId").GetGuid(), retry.GetProperty("body").GetProperty("runId").GetGuid());
        request["intent"] = "reanalyze";
        Assert.Equal(409, (await PostAsync(page, messages, request)).GetProperty("status").GetInt32());
        request["intent"] = "regenerate";
        request["requestId"] = Guid.NewGuid();
        foreach (var field in new[] { "evidenceId", "scope", "text", "taskId", "tools" })
        {
            var forged = request.DeepClone();
            forged[field] = field == "scope" ? JsonNode.Parse(turns[0].GetProperty("scope").GetRawText()) : ids.First();
            Assert.Equal(400, (await PostAsync(page, messages, forged)).GetProperty("status").GetInt32());
            Assert.Equal(400, await site.DirectPostAsync(messages, JsonSerializer.SerializeToElement(forged)));
        }
        Assert.Equal(2, (await ReadAsync(conversation)).GetProperty("turns").GetArrayLength());

        Assert.Equal(originalCalls, site.ModelInput);

        // A model referring to the original execution cannot publish a claim with that old identifier.
        site.InjectModelFault(ids.First());
        var stale = await PostAsync(page, messages, request);
        Assert.Equal(202, stale.GetProperty("status").GetInt32());
        var staleRun = "/api/ai/file-qa/runs/" + stale.GetProperty("body").GetProperty("runId").GetGuid();
        var gap = await ReadAsync(staleRun);
        Assert.Equal("gap", gap.GetProperty("segments")[0].GetProperty("kind").GetString());
        var events = await page.EvaluateAsync<string>("async path => (await fetch(path)).text()", staleRun + "/events");
        Assert.Contains("证据不足", events);
        Assert.DoesNotContain("75℃", events);
        site.InjectModelFault("");
        var sent = site.ModelInput;
        request["parentMessageId"] = gap.GetProperty("outputMessageId").GetGuid();
        request["requestId"] = Guid.NewGuid();
        var missing = await PostAsync(page, messages, request);
        Assert.Equal(409, missing.GetProperty("status").GetInt32());
        Assert.Equal("reanalyze", missing.GetProperty("body").GetProperty("code").GetString());
        Assert.Equal(sent, site.ModelInput);
        Assert.Equal(3, (await ReadAsync(conversation)).GetProperty("turns").GetArrayLength());

        await page.GotoAsync(site.Home + "?fileConversation=" + conversation.Split('/').Last() +
            "&branch=" + gap.GetProperty("runId").GetGuid());
        var analyze = page.GetByRole(AriaRole.Button, new() { Name = "重新分析" });
        await analyze.WaitForAsync();
        var arrivals = site.Count(messages);
        var accept = false;
        var confirmation = "";
        async void Confirm(object? sender, IDialog dialog)
        {
            confirmation = dialog.Message;
            if (accept) await dialog.AcceptAsync();
            else await dialog.DismissAsync();
        }
        page.Dialog += Confirm;
        await analyze.ClickAsync();
        Assert.Contains("sample.txt · V3", confirmation);
        Assert.Equal(arrivals, site.Count(messages));
        var start = site.Decisions().Length;
        accept = true;
        var fresh = await page.RunAndWaitForResponseAsync(() => analyze.ClickAsync(),
            r => r.Url.EndsWith(messages, StringComparison.Ordinal));
        page.Dialog -= Confirm;
        Assert.Equal(202, fresh.Status);
        await page.GetByText("第 4 行", new() { Exact = false }).First.WaitForAsync();
        Assert.Contains("FileQa.Retrieve", site.Decisions().Skip(start));
        Assert.Contains("FileRead.Check", site.Decisions().Skip(start));
        var latest = (await ReadAsync(conversation)).GetProperty("turns");
        Assert.Equal(4, latest.GetArrayLength());
        Assert.Equal(selected.GetProperty("versionId").GetGuid(),
            latest[3].GetProperty("scope").GetProperty("files")[0].GetProperty("versionId").GetGuid());
        Assert.Contains("75℃", latest[3].GetProperty("segments")[0].GetProperty("text").GetString());

        request["parentMessageId"] = original;
        request["requestId"] = Guid.NewGuid();
        var captured = site.ModelInput;
        Assert.Equal(4, captured.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        await using var other = await site.NewContextAsync();
        var alice = await site.LoginAsync(other, "alice");
        Assert.Equal(404, (await PostAsync(alice, messages, request)).GetProperty("status").GetInt32());
        await page.GotoAsync(site.FileHome + "#/file-qa");
        await page.Locator("article").Filter(new() { HasText = "sample.txt · V4" }).Locator("button.ant-btn-primary").ClickAsync();
        await page.WaitForURLAsync(site.Home + "?fileConversation=*");
        await input.WaitForAsync();
        var second = "/api/ai/file-qa/conversations/" + page.Url.Split('=').Last() + "/messages";
        Assert.NotEqual(messages, second);
        Assert.Equal(400, (await PostAsync(page, second, request)).GetProperty("status").GetInt32());
        await site.RecycleManualAsync(false);
        Assert.Equal(404, (await PostAsync(page, messages, request)).GetProperty("status").GetInt32());
        await site.RecycleManualAsync(true);
        await site.RevokeRegenerationAsync();
        arrivals = site.Count(messages);
        Assert.Equal(403, (await PostAsync(page, messages, request)).GetProperty("status").GetInt32());
        Assert.Equal(arrivals, site.Count(messages));
        Assert.Equal(403, await site.DirectPostAsync(messages, JsonSerializer.SerializeToElement(request)));
        await site.AssertDerivationAuditAsync("ApiDenied");
        await site.RestoreExcerptAsync();
        await site.RevokeLaunchAsync();
        foreach (var intent in new[] { "regenerate", "reanalyze" })
        {
            request["intent"] = intent;
            var denied = await PostAsync(page, messages, request);
            Assert.Contains(denied.GetProperty("status").GetInt32(), new[] { 403, 404 });
            Assert.DoesNotContain("75℃", denied.GetRawText());
        }
        Assert.Equal(captured, site.ModelInput);
    }

    private static Task<JsonElement> PostAsync(IPage page, string url, JsonNode request) =>
        page.EvaluateAsync<JsonElement>("""
            async ([url,body]) => {
                const result = await fetch(url, {method:'POST', body,
                  headers:{'Content-Type':'application/json','X-Nexus-CSRF':'1'}});
                return {status:result.status, body:await result.json().catch(() => null)};
            }
            """, new[] { url, request.ToJsonString() });
}
