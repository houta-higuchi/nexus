using System.Text.Json;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;
using static Nexus.Iam.IntegrationTests.Fixtures.FileHistoryRequests;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FileHistoryBrowserTests
{
    public FileHistoryBrowserTests()
    {
    }

    [AiBrowserFact]
    public async Task History_search_and_replay_recheck_the_original_selection_after_regeneration()
    {
        await using var site = new AiBrowserFixture("Assistant", "FileQa");
        await site.StartFileHistoryAsync();
        await using var context = await site.NewContextAsync();
        var page = await site.LoginToIamAsync(context, "bob");
        const string search = "/api/ai/file-qa/conversations";
        const string query = search + "?q=75";
        const string clause = "E001 上限为 75℃。";
        const string title = "E001 的温度上限是多少？";
        var independent = await AskAsync(site, page, "pump.md · V1", "E001 上限是多少？");
        Assert.Contains("73℃", await FetchAsync(page, independent));
        var conversation = await AskAsync(site, page, "sample.txt · V3", title);
        var messages = conversation + "/messages";
        var response = await page.RunAndWaitForResponseAsync(
            () => page.GetByRole(AriaRole.Button, new() { Name = "重新生成" }).ClickAsync(),
            r => r.Url.EndsWith(messages, StringComparison.Ordinal));
        Assert.Equal(202, response.Status);
        await page.GetByLabel("会话分支").WaitForAsync();
        await page.Locator("article .location").First.WaitForAsync();
        var view = JsonSerializer.Deserialize<JsonElement>(await FetchAsync(page, conversation));
        var version = view.GetProperty("launchFiles")[0].GetProperty("versionId").GetGuid();
        var turns = view.GetProperty("turns");
        Assert.Equal(2, turns.GetArrayLength());
        var runs = turns.EnumerateArray().Select(turn => "/api/ai/file-qa/runs/" + turn.GetProperty("runId").GetGuid()).ToArray();
        var ids = turns.EnumerateArray().Select(turn =>
            turn.GetProperty("segments")[0].GetProperty("evidenceIds")[0].GetString()!).ToArray();
        Assert.NotEqual(ids[0], ids[1]);
        var citations = runs.Select((run, i) => run + "/evidence/" + ids[i]).ToArray();
        var paths = runs.Concat(citations).Concat(runs.Select(run => run + "/events")).ToArray();
        foreach (var path in paths) Assert.Contains(clause, await FetchAsync(page, path));
        Assert.DoesNotContain("75℃", await FetchAsync(page, runs[0] + "/events", after: "1"));
        Assert.Empty(await FetchAsync(page, runs[1] + "/events", after: "2"));
        Assert.DoesNotContain("75℃", await FetchAsync(page, runs[0] + "/evidence/" + ids[1], 404));
        var preview = citations[0] + "/preview";
        Assert.Contains(clause, await FetchAsync(page, preview));

        var rows = JsonSerializer.Deserialize<JsonElement>(await FetchAsync(page, query));
        var row = Assert.Single(rows.EnumerateArray());
        Assert.Equal(title, row.GetProperty("title").GetString());
        Assert.Equal(turns[1].GetProperty("runId").GetGuid(), row.GetProperty("branch").GetGuid());
        Assert.Contains("75℃", row.GetProperty("snippet").GetString());
        Assert.DoesNotContain(clause, row.GetProperty("snippet").GetString());
        Assert.Equal(200, await site.DirectAsync(search));
        await site.AssertDerivationAuditAsync("ApiAllowed");
        await FetchAsync(page, search + "?q=a&q=b", 400);
        await FetchAsync(page, search + "?q=" + new string('x', 129), 400);
        var arrivals = site.Count(search);
        await site.RevokeSearchFilterAsync();
        await FetchAsync(page, query, 403);
        Assert.Equal(arrivals, site.Count(search));
        Assert.Equal(403, await site.DirectAsync(search));
        await site.AssertDerivationAuditAsync("ApiDenied");
        await site.RestoreExcerptAsync();

        void Hidden(string body)
        {
            foreach (var marker in new[] { "75℃", "sample.txt", title, version.ToString(), ids[0], ids[1] })
                Assert.DoesNotContain(marker, body);
        }
        // Re-authorize between probes so every endpoint must see a new grant and its subsequent revocation.
        await using var author = await site.NewContextAsync();
        var editor = await site.GrantEditorAsync(author);
        // File issued this launch while V3 was readable. Withdraw it before the first redemption.
        var selection = await context.NewPageAsync();
        await selection.GotoAsync(site.FileHome + "#/file-qa");
        await selection.GetByText("sample.txt · V3").First.WaitForAsync();
        var issued = await FetchAsync(selection, "/api/file/assistant-launches", command: JsonSerializer.Serialize(new
        {
            requestId = Guid.NewGuid(), items = new[]
            {
                new { fileId = view.GetProperty("launchFiles")[0].GetProperty("fileId").GetGuid(),
                    versionId = version, selection = "current" }
            }
        }));
        await selection.CloseAsync();
        var redeem = JsonSerializer.Serialize(new
        {
            requestId = Guid.NewGuid(), launchId = JsonSerializer.Deserialize<JsonElement>(issued).GetProperty("launchId").GetGuid()
        });
        const string start = "/api/ai/file-qa/launches/redeem";
        var reads = site.OriginalReads;
        await site.RevokeManualGrantAsync(editor, version, "qa");
        Hidden(await FetchAsync(page, start, 409, command: redeem));
        Hidden(await site.CheckedDirectAsync(start, 409, redeem));
        Assert.Equal(reads, site.OriginalReads);
        await site.RestoreManualGrantAsync(editor, "qa");
        Assert.Contains("conversationId", await FetchAsync(page, start, command: redeem));
        var originalModel = site.ModelInput;
        foreach (var path in new[] { conversation, query, runs[1], runs[1] + "/events", citations[1], messages })
        {
            var command = path == messages ? response.Request.PostData : null;
            var allowed = path == messages ? 202 : 200;
            var marker = path == messages ? turns[1].GetProperty("runId").GetString()! : "75℃";
            Assert.Contains(marker, await FetchAsync(page, path, allowed, command: command));
            Assert.Contains(marker, await site.CheckedDirectAsync(path, allowed, command));
            await site.RevokeManualGrantAsync(editor, version, "qa");
            var denied = path == query ? 200 : path == conversation || path == messages ? 404 : 403;
            var filtered = await FetchAsync(page, path, denied, command: command);
            var direct = await site.CheckedDirectAsync(path, denied, command);
            Hidden(filtered);
            Hidden(direct);
            if (path == query)
            {
                Assert.Equal("[]", filtered);
                Assert.Equal("[]", direct);
            }
            await site.RestoreManualGrantAsync(editor, "qa");
        }
        Assert.Equal(originalModel, site.ModelInput);
        await site.RestrictHistoryReaderAsync();
        await using var other = await site.NewContextAsync();
        var alice = await site.LoginAsync(other, "alice");
        Assert.Equal("[]", await FetchAsync(alice, query));
        foreach (var path in paths.Append(conversation)) Hidden(await FetchAsync(alice, path, 404));

        site.UnavailableOperation = "FileRead.Check";
        foreach (var path in paths.Append(query).Append(conversation)) Hidden(await FetchAsync(page, path, 503));
        site.UnavailableOperation = null;
        await site.RevokeManualGrantAsync(version, "preview");
        Hidden(await FetchAsync(page, preview, 403));
        Assert.Contains("75℃", await FetchAsync(page, conversation));
        Assert.Contains("75℃", await FetchAsync(page, query));
        Assert.Contains(clause, await FetchAsync(page, citations[0]));

        var model = site.ModelInput;
        await site.RevokeManualGrantAsync(version, "qa");
        foreach (var path in paths)
        {
            Hidden(await FetchAsync(page, path, 403));
            Assert.Equal(403, await site.DirectAsync(path));
        }
        Hidden(await FetchAsync(page, runs[0] + "/events", 403, after: "1"));
        Hidden(await FetchAsync(page, conversation, 404));
        Assert.Equal(404, await site.DirectAsync(conversation));
        Hidden(await FetchAsync(page, messages, 404, command: response.Request.PostData!));
        foreach (var intent in new[] { "regenerate", "reanalyze" })
            Hidden(await FetchAsync(page, messages, 404, command: JsonSerializer.Serialize(new
            {
                intent, requestId = Guid.NewGuid(), parentMessageId = turns[1].GetProperty("outputMessageId").GetGuid()
            })));
        Assert.Equal("[]", await FetchAsync(page, query));
        var remaining = await FetchAsync(page, search);
        Hidden(remaining);
        Assert.Equal(independent, search + "/" + Assert.Single(JsonSerializer.Deserialize<JsonElement>(remaining)
            .EnumerateArray()).GetProperty("conversationId").GetGuid());
        Assert.Contains("73℃", await FetchAsync(page, independent));
        Assert.Equal(model, site.ModelInput);
        await page.GetByLabel("会话分支").SelectOptionAsync(new SelectOptionValue { Index = 0 });
        await page.GetByRole(AriaRole.Alert).Filter(new() { HasText = "重新选择" }).WaitForAsync();
        Hidden(await page.Locator("body").InnerTextAsync());
    }
}
