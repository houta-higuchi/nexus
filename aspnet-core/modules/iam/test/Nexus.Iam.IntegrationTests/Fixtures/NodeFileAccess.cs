using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

// 每次调用启动独立的 Node 进程。标准输入输出只用于传送一次 HTTP 交互，不回显凭据。
internal static class NodeFileAccess
{
    public static async Task<JsonElement> CallAsync(HttpClient host, string operation, object config, object input,
        HttpStatusCode expected = HttpStatusCode.OK, HttpClient? file = null)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !System.IO.File.Exists(Path.Combine(root.FullName, "Nexus.slnx"))) root = root.Parent;
        var start = new ProcessStartInfo("node")
        {
            WorkingDirectory = Path.Combine(root!.Parent!.FullName, "nodejs", "packages", "file-access"),
            ArgumentList = { "test/iam-host.mjs" },
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true
        };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        using var child = Process.Start(start)!;
        try
        {
            var origin = host.BaseAddress!.GetLeftPart(UriPartial.Authority);
            await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { origin, operation, config, input }));
            var path = operation switch
            {
                "machineToken" => "/connect/token",
                "onlineContent" => "/authorization/v1/file-qa-delegations",
                _ => "/authorization/v1/decisions"
            };
            await ForwardAsync(host, HttpMethod.Post, origin + path, expected);
            if (operation == "onlineContent")
            {
                var target = JsonSerializer.SerializeToElement(input).GetProperty("version");
                var route = $"/internal/file/files/{target.GetProperty("fileId")}/versions/{target.GetProperty("versionId")}/qa/content?requireCurrent=false";
                await ForwardAsync(file!, HttpMethod.Get, new Uri(file!.BaseAddress!, route).AbsoluteUri, HttpStatusCode.OK);
            }

            async Task ForwardAsync(HttpClient client, HttpMethod method, string url, HttpStatusCode status)
            {
                var frame = await ReadAsync();
                Assert.Equal(url, frame.GetProperty("url").GetString());
                Assert.Equal(method.Method, frame.GetProperty("method").GetString());
                using var request = new HttpRequestMessage(method, url);
                if (method == HttpMethod.Post)
                    request.Content = new ByteArrayContent(Convert.FromBase64String(frame.GetProperty("body").GetString()!));
                if (method == HttpMethod.Get)
                {
                    var login = JsonSerializer.SerializeToElement(input).GetProperty("userToken").GetString()!;
                    Assert.False(frame.ToString().Contains(login, StringComparison.Ordinal));
                }
                foreach (var header in frame.GetProperty("headers").EnumerateObject())
                    if (!request.Headers.TryAddWithoutValidation(header.Name, header.Value.GetString()))
                        request.Content!.Headers.Add(header.Name, header.Value.GetString());
                using var response = await client.SendAsync(request, ct);
                Assert.Equal(status, response.StatusCode);
                var headers = response.Headers.Concat(response.Content.Headers)
                    .ToDictionary(h => h.Key, h => string.Join(", ", h.Value));
                var body = await response.Content.ReadAsByteArrayAsync(ct);
                await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { status = (int)response.StatusCode, headers, body }));
            }
            child.StandardInput.Close();
            var result = await ReadAsync();
            await child.WaitForExitAsync(ct);
            Assert.Equal(0, child.ExitCode);
            return result.GetProperty("value");
        }
        finally
        {
            if (!child.HasExited) child.Kill();
        }

        async Task<JsonElement> ReadAsync()
        {
            var line = await child.StandardOutput.ReadLineAsync(ct);
            return JsonSerializer.Deserialize<JsonElement>(line ?? throw new IOException("Node 联调进程未返回预期数据"));
        }
    }
}
