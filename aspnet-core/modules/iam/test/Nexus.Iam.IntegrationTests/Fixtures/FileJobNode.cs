using System.Diagnostics;
using System.Net;
using System.Text.Json.Nodes;
using System.Text.Json;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

// TestServer transport only. Nested requests exercise IAM -> Assistant -> IAM reentrancy.
internal sealed class FileJobNode : HttpMessageHandler
{
    private readonly FileAuthorizationFixture site;
    private Process? process;
    internal int Checks;
    internal int Reads;
    internal Func<HttpRequestMessage, Task>? BeforeRead;
    internal Func<HttpResponseMessage, Task>? CheckRead;
    internal Action<HttpRequestMessage>? BeforeIssue;
    internal Action<HttpRequestMessage>? BeforeVerify;
    internal Action<JsonNode>? ChangeVerification;
    internal string? Relation;
    internal readonly List<Guid> Calls = [];
    internal readonly List<int> Statuses = [];

    public FileJobNode(FileAuthorizationFixture site)
    {
        this.site = site;
    }

    public async Task StartAsync(object settings)
    {
        if (process != null)
        {
            await CommandAsync("close", new { });
            process.StandardInput.Close();
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
            process.Dispose();
        }
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !System.IO.File.Exists(Path.Combine(root.FullName, "Nexus.slnx"))) root = root.Parent;
        process = Process.Start(new ProcessStartInfo("node")
        {
            WorkingDirectory = Path.Combine(root!.Parent!.FullName, "nodejs", "services", "ai-api"),
            ArgumentList = { "test/file-job-host.mjs" },
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true
        })!;
        Assert.True((await ExchangeAsync(settings, CancellationToken.None)).GetBoolean());
    }

    public Task<JsonElement> CommandAsync(string command, object input) =>
        ExchangeAsync(new { command, input }, CancellationToken.None);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Assert.Equal("assistant.test", request.RequestUri!.Host);
        Assert.Equal(HttpMethod.Post, request.Method);
        Checks++;
        BeforeVerify?.Invoke(request);
        var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct))!;
        ChangeVerification?.Invoke(body);
        var input = new
        {
            path = request.RequestUri.PathAndQuery, authorization = request.Headers.Authorization?.ToString(),
            body
        };
        var code = await ExchangeAsync(new { command = "verify", input }, ct);
        return new HttpResponseMessage((HttpStatusCode)code.GetInt32());
    }

    private async Task<JsonElement> ExchangeAsync(object frame, CancellationToken ct)
    {
        var child = process!;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(90));
        while (true)
        {
            await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(frame));
            var line = await child.StandardOutput.ReadLineAsync(timeout.Token);
            var next = JsonSerializer.Deserialize<JsonElement>(line ?? throw new IOException("Node disconnected"));
            if (next.TryGetProperty("value", out var result)) return result;
            if (next.TryGetProperty("failure", out var failed))
                Assert.Fail("Node operation failed " + failed + " after HTTP " + string.Join(",", Statuses));
            var url = new Uri(next.GetProperty("url").GetString()!);
            using var client = url.Host switch
            {
                "iam.example.org" => site.Identity.Api(),
                "issuer.test" => site.Auth(),
                "api.file.example.org" => site.Anonymous(),
                _ => throw new InvalidOperationException()
            };
            if (url.Host == "issuer.test") url = new Uri(client.BaseAddress!, url.PathAndQuery);
            var method = new HttpMethod(next.GetProperty("method").GetString()!);
            using var request = new HttpRequestMessage(method, url);
            var body = Convert.FromBase64String(next.GetProperty("body").GetString()!);
            if (body.Length > 0) request.Content = new ByteArrayContent(body);
            foreach (var header in next.GetProperty("headers").EnumerateObject())
                if (!request.Headers.TryAddWithoutValidation(header.Name, header.Value.GetString()))
                    request.Content!.Headers.Add(header.Name, header.Value.GetString());
            if (url.AbsolutePath.EndsWith("/file-qa-delegations")) BeforeIssue?.Invoke(request);
            if (url.Host == "api.file.example.org" && request.Headers.Contains("X-Nexus-Task-Id"))
            {
                Reads++;
                Calls.Add(Guid.Parse(request.Headers.GetValues("X-Nexus-Call-Id").Single()));
                Assert.False(request.Headers.ToString().Contains(Relation!, StringComparison.Ordinal));
                if (BeforeRead != null) await BeforeRead(request);
            }
            using var response = await client.SendAsync(request, timeout.Token);
            if (url.Host == "api.file.example.org" && request.Headers.Contains("X-Nexus-Task-Id") && CheckRead != null)
                await CheckRead(response);
            Statuses.Add((int)response.StatusCode);
            if (response.Headers.TryGetValues("X-Nexus-Task-Proof", out var values)) Relation = values.Single();
            var headers = response.Headers.Concat(response.Content.Headers).ToDictionary(x => x.Key, x => string.Join(", ", x.Value));
            frame = new { status = (int)response.StatusCode, headers, body = await response.Content.ReadAsByteArrayAsync(ct) };
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && process != null)
        {
            if (!process.HasExited) process.Kill();
            process.Dispose();
            process = null;
        }
        base.Dispose(disposing);
    }
}
