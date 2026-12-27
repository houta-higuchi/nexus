using System.Text;
using System.Text.Json;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.TestBase.Logging;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class AttachmentBrowserTests
{
    private const string Root = "/api/ai/private-attachments";
    private const string Line = "E001 上限为 75℃。";
    private const string Text = "合成\n" + Line;
    private const string Name = "校验.txt";

    public AttachmentBrowserTests()
    {
    }

    [AiBrowserFact]
    public async Task Only_the_owner_can_use_the_private_version_until_expiryAsync()
    {
        await using var fixture = new AiBrowserFixture("Assistant", "Attachment");
        await fixture.StartAttachmentAsync();
        using var log = new CapturedLogs();
        fixture.CaptureFileAudit(log);
        await using var context = await fixture.NewContextAsync();
        var page = await fixture.LoginAsync(context, "alice");
        var versions = new HashSet<Guid>();
        foreach (var width in new[] { 1280, 375 })
        foreach (var method in new[] { "select", "drop", "paste" })
        {
            await page.SetViewportSizeAsync(width, 800);
            if (versions.Count > 0) await page.GotoAsync(fixture.Home);
            await page.GetByLabel("私有附件").WaitForAsync();
            var sample = await AskAsync(fixture, page, method);
            Assert.True(versions.Add(sample.File.GetProperty("versionId").GetGuid()));
            if (versions.Count == 1)
            {
                await fixture.AssertAttachmentAuditAsync(log, sample.File.GetProperty("versionId").GetString()!);
                await fixture.AssertAttachmentExcludedAsync(sample.File);
                await CheckIsolationAsync(fixture, page, sample.File, sample.Chat, sample.Run, sample.Evidence);
            }
            if (versions.Count == 6)
                await CheckExpiryAsync(fixture, page, log, sample.File, sample.Chat, sample.Run, sample.Evidence);
        }
    }

    internal static async Task AssertClosedAsync(IPage page)
    {
        var posts = new System.Collections.Concurrent.ConcurrentQueue<string>();
        void Observe(object? sender, IRequest request)
        {
            if (request.Method == "POST") posts.Enqueue(new Uri(request.Url).AbsolutePath);
        }
        page.Request += Observe;
        try
        {
            foreach (var width in new[] { 375, 1280 })
            {
                await page.SetViewportSizeAsync(width, 800);
                await page.GetByText("附件上传暂未开放").WaitForAsync();
                Assert.Equal(0, await page.Locator("input[type=file]").CountAsync());
                var question = page.GetByLabel("输入问题");
                await question.FillAsync("纯文本");
                await TransferAsync(page, "drop");
                await TransferAsync(page, "paste");
                Assert.Equal("纯文本", await question.InputValueAsync());
            }
            Assert.Empty(posts);
        }
        finally
        {
            page.Request -= Observe;
        }
    }

    private static async Task TransferAsync(IPage page, string method)
    {
        if (method == "select")
        {
            await page.GetByLabel("私有附件").SetInputFilesAsync(new FilePayload
            {
                Name = Name, MimeType = "text/plain", Buffer = Encoding.UTF8.GetBytes(Text)
            });
            return;
        }
        Assert.True(await page.EvaluateAsync<bool>("""
            ([type, name, text]) => {
                const data = new DataTransfer();
                data.setData('text/plain', '不应写入问题');
                data.items.add(new File([text], name, {type:'text/plain'}));
                const options = { bubbles:true, cancelable:true };
                const event = type === 'drop' ? new DragEvent(type, {...options, dataTransfer:data})
                    : new ClipboardEvent(type, {...options, clipboardData:data});
                return !document.dispatchEvent(event);
            }
            """, new[] { method, Name, Text }));
    }

    private static async Task<(JsonElement File, string Chat, string Run, string Evidence)> AskAsync(
        AiBrowserFixture fixture, IPage page, string method)
    {
        // Navigation discards the upload response body. Read the version back from the new page.
        var history = await page.RunAndWaitForResponseAsync(async () =>
        {
            var upload = await page.RunAndWaitForResponseAsync(() => TransferAsync(page, method), "**" + Root);
            Assert.True(upload.Status == 200, "Upload " + upload.Status + " " + string.Join(", ", fixture.ExecutionSteps.TakeLast(10)));
        }, "**" + Root + "/conversations/*");
        Assert.True(history.Status == 200, "History " + history.Status + " " + string.Join(", ", fixture.ExecutionSteps.TakeLast(10)));
        var file = (await history.JsonAsync())!.Value;
        Assert.Equal(1, file.GetProperty("version").GetInt32());
        var chat = new Uri(history.Url).AbsolutePath;
        await page.GetByText(Name + " · V1").WaitForAsync();
        Assert.EndsWith("?attachment=" + chat.Split('/').Last(), page.Url);
        var input = page.GetByLabel("输入问题");
        Assert.Equal("", await input.InputValueAsync());
        await input.FillAsync("E001 的上限是多少？");
        var message = await page.RunAndWaitForResponseAsync(() => input.PressAsync("Enter"), "**" + chat + "/messages");
        Assert.True(message.Status == 200, "Ask " + message.Status + " " + string.Join(", ", fixture.ExecutionSteps.TakeLast(10)));
        var run = Root + "/runs/" + (await message.JsonAsync())!.Value.GetProperty("runId");
        await fixture.RunAttachmentAsync();
        var answer = await RequestAsync(page, run);
        Assert.Equal("completed", answer.GetProperty("status").GetString());
        var citation = Assert.Single(answer.GetProperty("evidence").EnumerateArray());
        Assert.Equal(2, citation.GetProperty("first").GetInt32());
        Assert.Equal(2, citation.GetProperty("last").GetInt32());
        await page.Locator(".reply").GetByText("75℃").WaitForAsync();
        await page.GetByText("预览原文").ClickAsync();
        await page.GetByLabel("原文预览").GetByText(Line).WaitForAsync();
        var download = await page.RunAndWaitForDownloadAsync(() => page.GetByText("下载原件").ClickAsync());
        Assert.Equal(Name, download.SuggestedFilename);
        Assert.Equal(Encoding.UTF8.GetBytes(Text), await System.IO.File.ReadAllBytesAsync((await download.PathAsync())!));
        var evidence = run + "/evidence/" + citation.GetProperty("evidenceId");
        return (file, chat, run, evidence);
    }

    private static async Task CheckIsolationAsync(AiBrowserFixture fixture, IPage page,
        JsonElement file, string chat, string run, string evidence)
    {
        await using var other = await fixture.NewContextAsync();
        var bob = await fixture.LoginAsync(other, "bob");
        await bob.GetByLabel("私有附件").WaitForAsync();
        foreach (var path in new[] { chat, run, run + "/events", evidence + "/preview", evidence + "/download" })
            await RequestAsync(bob, path, 404);
        await RequestAsync(bob, chat + "/reuse", 404, new { requestId = Guid.NewGuid() });
        var reused = await RequestAsync(page, chat + "/reuse", 200, new { requestId = Guid.NewGuid() });
        Assert.NotEqual(chat.Split('/').Last(), reused.GetProperty("conversationId").GetString());
        var copy = await RequestAsync(page, Root + "/conversations/" + reused.GetProperty("conversationId"));
        foreach (var key in new[] { "fileId", "versionId", "version", "expiresAt" })
            Assert.True(JsonElement.DeepEquals(file.GetProperty(key), copy.GetProperty(key)));
        Assert.Empty(copy.GetProperty("turns").EnumerateArray());
        await CheckRevocationAsync(fixture, page, chat, run, evidence);
    }

    private static async Task CheckExpiryAsync(AiBrowserFixture fixture, IPage page, CapturedLogs log,
        JsonElement file, string chat, string run, string evidence)
    {
        var deadline = file.GetProperty("expiresAt").GetInt64();
        fixture.MoveAttachmentClock(deadline, false);
        await RequestAsync(page, evidence + "/preview");
        fixture.MoveAttachmentClock(deadline, true);
        foreach (var path in new[] { chat, run, run + "/events", evidence + "/preview", evidence + "/download" })
            await RequestAsync(page, path, 404);
        await fixture.SweepAttachmentsAsync(log, 6);
        await RequestAsync(page, chat, 404);
        await RequestAsync(page, run, 404);
        await page.ReloadAsync();
        await page.GetByRole(AriaRole.Alert).WaitForAsync();
        Assert.DoesNotContain(Line, await page.Locator("body").InnerTextAsync());
        Assert.Equal(0, await page.Locator(".reply").CountAsync());
    }

    private static async Task CheckRevocationAsync(AiBrowserFixture fixture, IPage page, string chat, string run, string evidence)
    {
        var messages = chat + "/messages";
        var input = new { requestId = Guid.NewGuid(), text = "E001 上限", owner = Guid.NewGuid() };
        await RequestAsync(page, messages, 400, input);
        Assert.Equal(400, await fixture.DirectPostAsync(messages, input));
        foreach (var operation in new[] { "Run", "Rerank", "Model" })
        {
            var sent = fixture.ExecutionSteps.Count(s => s == "model");
            var ranked = fixture.ExecutionSteps.Count(s => s == "rerank");
            var reply = await RequestAsync(page, messages, 200, new { requestId = Guid.NewGuid(), text = "E001 的上限是多少？" });
            var pending = Root + "/runs/" + reply.GetProperty("runId");
            await fixture.RevokeAttachmentAsync(operation);
            Assert.False((await fixture.WorkerAsync("wake")).GetBoolean());
            Assert.Equal("failed", (await RequestAsync(page, pending)).GetProperty("status").GetString());
            Assert.Equal(sent, fixture.ExecutionSteps.Count(s => s == "model"));
            Assert.Equal(ranked + (operation == "Model" ? 1 : 0), fixture.ExecutionSteps.Count(s => s == "rerank"));
            await fixture.RevokeAttachmentAsync(null);
        }
        var cancelled = await RequestAsync(page, messages, 200, new { requestId = Guid.NewGuid(), text = "E001" });
        var cancel = Root + "/runs/" + cancelled.GetProperty("runId") + "/cancel";
        var stopped = await RequestAsync(page, cancel, 200, new { requestId = Guid.NewGuid() });
        Assert.Equal("cancelled", stopped.GetProperty("status").GetString());

        await fixture.RevokeOriginalAsync(() => RequestAsync(page, evidence + "/download", 403));
        foreach (var (operation, path) in new[] { ("Download", evidence + "/download"), ("Replay", run + "/events"), ("Reuse", chat + "/reuse") })
        {
            await fixture.RevokeAttachmentAsync(operation);
            var arrivals = fixture.Count(path);
            var status = await page.EvaluateAsync<int>("""
                async url => (await fetch(url, url.endsWith('/reuse') ? {method:'POST',
                    headers:{'X-Nexus-CSRF':'1','Content-Type':'application/json'},
                    body:JSON.stringify({requestId:crypto.randomUUID()})} : {})).status
                """, path);
            Assert.Equal(403, status);
            Assert.Equal(arrivals, fixture.Count(path));
            Assert.Equal(403, operation == "Reuse" ? await fixture.DirectPostAsync(path, new { requestId = Guid.NewGuid() })
                : await fixture.DirectAsync(path));
            await fixture.RevokeAttachmentAsync(null);
        }
    }

    private static async Task<JsonElement> RequestAsync(IPage page, string path, int status = 200, object? body = null)
    {
        var response = await page.EvaluateAsync<JsonElement>("""
            async ([path, body]) => {
                const r = await fetch(path, body ? { method:'POST', body:JSON.stringify(body),
                    headers:{ 'X-Nexus-CSRF':'1', 'Content-Type':'application/json' } } : {});
                return {status:r.status, text:await r.text()};
            }
            """, new object?[] { path, body });
        Assert.Equal(status, response.GetProperty("status").GetInt32());
        var value = JsonSerializer.Deserialize<JsonElement>(response.GetProperty("text").GetString()!);
        if (status != 200)
        {
            Assert.Equal(new[] { "code", "correlationId" }, value.EnumerateObject().Select(item => item.Name).Order());
            Assert.DoesNotContain(Line, value.ToString());
        }
        return value;
    }
}
