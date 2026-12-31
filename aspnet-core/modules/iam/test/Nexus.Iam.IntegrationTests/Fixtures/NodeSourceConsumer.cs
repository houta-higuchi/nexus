using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal static class NodeSourceConsumer
{
    public static async Task<JsonElement> ConsumeAsync(FileAuthorizationFixture site, object config, string database,
        string command = "consume", string? expectedError = null, Func<HttpResponseMessage, Task>? observe = null,
        HttpClient? user = null)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !System.IO.File.Exists(Path.Combine(root.FullName, "Nexus.slnx"))) root = root.Parent;
        var cleanup = command == "cleanup";
        var start = new ProcessStartInfo("node")
        {
            WorkingDirectory = Path.Combine(root!.Parent!.FullName, "nodejs",
                cleanup ? "services/ai-api" : "modules/knowledge/core"),
            ArgumentList = { cleanup ? "test/cleanup-host.mjs" : "test/source-host.mjs" },
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true
        };
        using var auth = site.Auth();
        using var iam = site.Identity.Api();
        using var file = site.Anonymous();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        using var child = Process.Start(start)!;
        var ct = timeout.Token;
        var requests = new List<string>();
        try
        {
            await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { config, database, command }));
            while (true)
            {
                var line = await child.StandardOutput.ReadLineAsync(ct);
                var frame = JsonSerializer.Deserialize<JsonElement>(line ?? throw new IOException("Node 未返回消费结果"));
                if (frame.TryGetProperty("result", out var result))
                {
                    await child.WaitForExitAsync(ct);
                    Assert.Equal(0, child.ExitCode);
                    if (result.GetProperty("status").GetString() == "rejected") Assert.Empty(requests);
                    if (expectedError != null)
                    {
                        Assert.Equal("failed", result.GetProperty("status").GetString());
                        Assert.True(requests.LastOrDefault()?.EndsWith(expectedError, StringComparison.Ordinal) == true,
                            string.Join(", ", requests));
                    }
                    else Assert.True(result.GetProperty("status").GetString() != "failed", string.Join(", ", requests));
                    return result;
                }
                if (frame.TryGetProperty("fileId", out var id))
                {
                    var check = $"/api/file/files/{id.GetGuid()}/versions/{frame.GetProperty("versionId").GetGuid()}/eligibility/qa";
                    using var eligibility = await user!.PostAsync(check, null, ct);
                    Assert.Contains((int)eligibility.StatusCode, new[] { 204, 403, 404 });
                    await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new
                    {
                        allowed = (int)eligibility.StatusCode == 204
                    }));
                    continue;
                }
                var url = new Uri(frame.GetProperty("url").GetString()!);
                Assert.Equal("https", url.Scheme);
                var target = url.Host switch
                {
                    "issuer.test" when url.AbsolutePath == "/connect/token" => auth,
                    "authority.test" when url.AbsolutePath is "/authorization/v1/decisions" or "/authorization/v1/file-qa-decisions" => iam,
                    "file.test" when cleanup && url.AbsolutePath == "/internal/file/version-retirements/check" => file,
                    "file.test" when !cleanup && url.AbsolutePath.StartsWith("/internal/file/index-scopes/", StringComparison.Ordinal) => file,
                    _ => throw new InvalidOperationException()
                };
                requests.Add(url.AbsolutePath);
                using var request = new HttpRequestMessage(new HttpMethod(frame.GetProperty("method").GetString()!),
                    target == file ? url : new Uri(target.BaseAddress!, url.PathAndQuery));
                if (request.Method == HttpMethod.Post)
                    request.Content = new ByteArrayContent(Convert.FromBase64String(frame.GetProperty("body").GetString()!));
                foreach (var header in frame.GetProperty("headers").EnumerateObject())
                    if (!request.Headers.TryAddWithoutValidation(header.Name, header.Value.GetString()))
                        request.Content!.Headers.Add(header.Name, header.Value.GetString());
                using var response = await target.SendAsync(request, ct);
                if (observe != null && target == file) await observe(response);
                var status = (int)response.StatusCode;
                requests[^1] += " " + status;
                var headers = response.Headers.Concat(response.Content.Headers).ToDictionary(h => h.Key, h => string.Join(", ", h.Value));
                var body = await response.Content.ReadAsByteArrayAsync(ct);
                await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { status, headers, body }));
            }
        }
        finally
        {
            if (!child.HasExited) child.Kill();
        }
    }
}
