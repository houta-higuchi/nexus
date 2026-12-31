using System.Text.Json;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class AssistantHistorySsoTests
{
    public AssistantHistorySsoTests()
    {
    }

    private static async Task<JsonElement> RequestAsync(IPage page, string path, object? body = null,
        int status = 200, string? method = null)
    {
        var result = await page.EvaluateAsync<JsonElement>("""
            async ({ path, method, body }) => {
                const start = performance.now();
                const response = await fetch('/api/ai/' + path, {
                    method, signal: AbortSignal.timeout(30000),
                    headers: { 'X-Nexus-CSRF': '1', ...body && { 'Content-Type': 'application/json' } },
                    body: body ? JSON.stringify(body) : undefined
                });
                return { status: response.status, text: await response.text(), ms: Math.round(performance.now() - start) };
            }
            """, new { path, method = method ?? (body == null ? "GET" : "POST"), body });
        var actual = result.GetProperty("status").GetInt32();
        var elapsed = result.GetProperty("ms").GetInt32();
        Assert.True(status == actual, $"{path} expected {status}, received {actual} after {elapsed}ms");
        var text = result.GetProperty("text").GetString()!;
        if (status == 200 && path.EndsWith("/events", StringComparison.Ordinal))
            Assert.Contains("event: terminal", text);
        else if (status == 200 || status == 201 || status == 202 || status == 409)
            return JsonSerializer.Deserialize<JsonElement>(text);
        return default;
    }

    private static async Task<string> CreateAsync(IPage page, bool temporary = false)
    {
        var created = await RequestAsync(page, "conversations",
            new { requestId = Guid.NewGuid().ToString(), assistantId = "general", temporary }, 201);
        return "conversations/" + created.GetProperty("conversationId").GetString();
    }

    private static async Task<JsonElement> AskAsync(IPage page, string path, string text,
        string? parent = null, string? edit = null)
    {
        var data = new Dictionary<string, object>
        {
            ["requestId"] = Guid.NewGuid().ToString(), ["intent"] = "ask",
            ["text"] = text, ["scope"] = new { mode = "auto" }
        };
        if (parent != null) data["parentMessageId"] = parent;
        if (edit != null) data["editMessageId"] = edit;
        return await CompleteAsync(page, path, data);
    }

    private static async Task<JsonElement> CompleteAsync(IPage page, string path, object body)
    {
        var submitted = await RequestAsync(page, path + "/messages", body, 202);
        var id = submitted.GetProperty("runId").GetString();
        await RequestAsync(page, $"runs/{id}/events");
        var turns = (await RequestAsync(page, path)).GetProperty("turns");
        var result = turns.EnumerateArray().Single(row => row.GetProperty("runId").GetString() == id);
        Assert.Equal("Completed", result.GetProperty("state").GetString());
        return result;
    }

    private static string Output(JsonElement turn) => turn.GetProperty("outputMessageId").GetString()!;

    private static string Answer(JsonElement turn) => string.Concat(turn.GetProperty("segments")
        .EnumerateArray().Select(part => part.GetProperty("text").GetString()));

    [AiBrowserFact]
    public async Task Members_manage_only_their_own_conversations_and_return_to_a_pending_runAsync()
    {
        await using var site = new AiBrowserFixture("Assistant", "History");
        await site.StartAsync("Assistant.History");
        await using var first = await site.NewContextAsync();
        var alice = await site.LoginAsync(first, "alice");
        Assert.Empty((await RequestAsync(alice, "conversations")).EnumerateArray());
        await using var second = await site.NewContextAsync();
        var bob = await site.LoginAsync(second, "bob");

        var path = await CreateAsync(alice);
        await RequestAsync(alice, path + "/messages", new
        {
            requestId = "closed", intent = "ask", text = "未授权",
            scope = new { mode = "selectedOnly", files = new[] { new { fileId = "A", versionId = "v1" } } }
        }, 403);
        Assert.Empty((await RequestAsync(alice, path)).GetProperty("turns").EnumerateArray());
        var root = await AskAsync(alice, path, "共同起点 甲");
        var other = await CreateAsync(bob);
        await AskAsync(bob, other, "共同起点 乙");
        const string search = "conversations?q=共同起点";
        var mine = Assert.Single((await RequestAsync(alice, search)).EnumerateArray());
        Assert.Equal("共同起点 甲", mine.GetProperty("title").GetString());
        var theirs = Assert.Single((await RequestAsync(bob, search)).EnumerateArray());
        Assert.Equal("共同起点 乙", theirs.GetProperty("snippet").GetString());
        await RequestAsync(bob, path, status: 404);
        Assert.Equal(404, await site.DirectAsync("/api/ai/" + path));
        var rename = new { requestId = "rename", title = "个人计划", pinned = true };
        await RequestAsync(bob, path + "/changes", rename, 404);
        await RequestAsync(bob, path, status: 404, method: "DELETE");

        var old = await AskAsync(alice, path, "原稿", Output(root));
        var edit = await AskAsync(alice, path, "修订稿", Output(root), old.GetProperty("inputMessageId").GetString());
        Assert.NotEqual(old.GetProperty("inputMessageId").GetString(), edit.GetProperty("inputMessageId").GetString());
        Assert.NotEqual(Output(old), Output(edit));
        Assert.Contains("一句话点明结论", Answer(edit));
        Assert.Equal(Output(root), edit.GetProperty("parentMessageId").GetString());
        var follow = await AskAsync(alice, path, "追问原文", Output(old));
        Assert.Contains("散会前确认", Answer(follow));
        Assert.Equal(Output(old), follow.GetProperty("parentMessageId").GetString());
        var hit = Assert.Single((await RequestAsync(alice, "conversations?q=原稿")).EnumerateArray());
        Assert.Equal(follow.GetProperty("runId").GetString(), hit.GetProperty("branch").GetString());

        var rejected = await RequestAsync(alice, path + "/messages",
            new { requestId = "retry", intent = "regenerate", parentMessageId = Output(edit) }, 409);
        Assert.Equal("reanalyze", rejected.GetProperty("code").GetString());
        var fresh = await CompleteAsync(alice, path,
            new { requestId = "fresh", intent = "reanalyze", parentMessageId = Output(edit) });
        Assert.NotEqual(Output(edit), Output(fresh));
        Assert.Contains("一句话点明结论", Answer(fresh));
        Assert.Equal(Output(root), fresh.GetProperty("parentMessageId").GetString());
        Assert.Equal(edit.GetProperty("inputMessageId").GetString(), fresh.GetProperty("inputMessageId").GetString());
        var turns = (await RequestAsync(alice, path)).GetProperty("turns");
        Assert.Equal(5, turns.GetArrayLength());
        Assert.True(JsonElement.DeepEquals(old, turns[1]));
        Assert.True(JsonElement.DeepEquals(edit, turns[2]));

        var temp = await CreateAsync(alice, true);
        Assert.True((await RequestAsync(alice, temp)).GetProperty("temporary").GetBoolean());
        var isolated = await AskAsync(alice, temp, "临时问题");
        Assert.Contains("合成演示环境", Answer(isolated));
        await RequestAsync(alice, temp + "/messages",
            new { requestId = "cross", intent = "ask", text = "越界追问", scope = new { mode = "auto" },
                parentMessageId = Output(root) }, 409);
        await RequestAsync(bob, temp, status: 404);

        await RequestAsync(alice, path + "/changes", rename, 204);
        await alice.ReloadAsync();
        var pinned = (await RequestAsync(alice, "conversations"))[0];
        Assert.Equal("个人计划", pinned.GetProperty("title").GetString());
        Assert.True(pinned.GetProperty("pinned").GetBoolean());
        await RequestAsync(alice, path + "/changes", new { requestId = "archive", archived = true }, 204);
        Assert.Empty((await RequestAsync(alice, search)).EnumerateArray());
        var archived = Assert.Single((await RequestAsync(alice, "conversations?archived=true&q=个人计划")).EnumerateArray());
        Assert.Equal(path, "conversations/" + archived.GetProperty("conversationId").GetString());
        await RequestAsync(alice, path, status: 204, method: "DELETE");
        Assert.Empty((await RequestAsync(alice, search + "&archived=true")).EnumerateArray());
        await RequestAsync(alice, path, status: 404);

        var waiting = await CreateAsync(alice);
        var submission = await RequestAsync(alice, waiting + "/messages",
            new { requestId = "wait", intent = "ask", scope = new { mode = "auto" }, text = "等待示例" }, 202);
        await alice.CloseAsync();
        Assert.Empty((await RequestAsync(bob, "tasks")).EnumerateArray());
        await RequestAsync(bob, waiting, status: 404);
        var next = await first.NewPageAsync();
        await next.GotoAsync(site.Home);
        var task = Assert.Single((await RequestAsync(next, "tasks")).EnumerateArray());
        var target = "conversations/" + task.GetProperty("conversationId").GetString();
        Assert.Equal(waiting, target);
        var turn = Assert.Single((await RequestAsync(next, target)).GetProperty("turns").EnumerateArray());
        Assert.Equal("WaitingForTask", turn.GetProperty("state").GetString());
        Assert.Equal(submission.GetProperty("runId").GetString(), task.GetProperty("runId").GetString());
        Assert.Equal(task.GetProperty("runId").GetString(), turn.GetProperty("runId").GetString());

        await site.GrantAsync();
        const string tasks = "/api/ai/tasks";
        var before = site.Count(tasks);
        await RequestAsync(next, "tasks", status: 403);
        Assert.Equal(before, site.Count(tasks));
        Assert.Equal(403, await site.DirectAsync(tasks));
        await site.AssertDenialsAsync();
    }
}
