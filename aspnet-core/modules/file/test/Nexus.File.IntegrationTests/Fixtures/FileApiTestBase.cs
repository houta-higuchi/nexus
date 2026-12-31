using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Nexus.File.Tasks;
using Nexus.File.Worker;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Nexus.File.HttpApi.Host;
using Nexus.Integration.TestBase.Fixtures;
using Xunit;

namespace Nexus.File.IntegrationTests.Fixtures;

public abstract class FileApiTestBase : IAsyncLifetime
{
    protected readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("nexus-file-api-");
    protected readonly TestEnvironment _environment = new TestEnvironment();
    protected IServiceProvider _services = null!;
    protected HttpClient _client = null!;

    protected FileApiTestBase()
    {
    }

    protected void Login(string name)
    {
        _client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", name);
    }

    protected sealed class SessionEndpoint : HttpMessageHandler
    {
        public SessionEndpoint()
        {
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://auth.example.test/auth/session?application=File", request.RequestUri?.AbsoluteUri);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            var token = request.Headers.Authorization!.Parameter;
            if (token == "offline") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway));
            if (token is not ("alice" or "bob"))
                return Task.FromResult(new HttpResponseMessage(token == "denied" ? HttpStatusCode.Forbidden : HttpStatusCode.Unauthorized));
            var sub = token == "alice" ? "fb891192-04ca-4529-95bb-917c5ffc2094" : "684a4239-dc02-4cef-a7a2-c311932f5855";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { sub, userName = token, realName = token, permissions = Array.Empty<string>() })
            });
        }
    }

    protected async Task<JsonElement> UploadAsync(string body, object metadata, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(body), "file", "report.txt");
        form.Add(new StringContent(JsonSerializer.Serialize(metadata)), "metadata");
        return await ReadAsync(await _client.PostAsync("/api/file/files", form), expected);
    }

    protected async Task<JsonElement> CreateAsync(object metadata, HttpStatusCode expected = HttpStatusCode.OK, long fileSize = 0)
    {
        return await ReadAsync(await _client.PostAsJsonAsync("/api/file/uploads",
            new { originalFileName = "updated.bin", fileSize, metadata }), expected);
    }

    protected static string PathOf(JsonElement session) => "/api/file/uploads/" + session.GetProperty("uploadId").GetGuid();

    protected static async Task<JsonElement> ReadAsync(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using (response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(expected == response.StatusCode, $"Expected {expected}, got {response.StatusCode} {text}");
            var result = JsonSerializer.Deserialize<JsonElement>(text);
            if (!response.IsSuccessStatusCode)
                Assert.False(string.IsNullOrWhiteSpace(result.GetProperty("error").GetProperty("message").GetString()));
            return result;
        }
    }

    protected async Task SetDefaultStorageAsync(Guid id, HttpStatusCode expected = HttpStatusCode.NoContent)
    {
        using var response = await _client.PostAsync($"/api/file/storages/{id}/default", null);
        Assert.Equal(expected, response.StatusCode);
    }

    protected async Task SetStorageStatusAsync(Guid id, string status, HttpStatusCode expected = HttpStatusCode.NoContent)
    {
        using var response = await _client.PutAsJsonAsync($"/api/file/storages/{id}/status", new { status });
        Assert.Equal(expected, response.StatusCode);
    }

    protected Process StartMergeWorker(params string[] configuration)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = _root.FullName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Nexus.File.Worker.dll"));
        // 仅传递显式选择的测试配置，不继承宿主环境中的云凭据。
        start.Environment.Clear();
        foreach (var name in new[] { "HOME", "PATH", "DOTNET_ROOT", "DOTNET_PROCESSOR_COUNT", "SystemRoot" })
            if (Environment.GetEnvironmentVariable(name) is { } value) start.Environment[name] = value;
        // 没有显式代理时 .NET 可能改用系统代理，后者不一定绕过 <桶名>.localhost。
        if (TransferStorage.UsesVirtualHost)
        {
            start.Environment["HTTP_PROXY"] = "http://127.0.0.1:1";
            start.Environment["HTTPS_PROXY"] = "http://127.0.0.1:1";
            start.Environment["NO_PROXY"] = "127.0.0.1,localhost,.localhost";
        }
        string[] keys = ["ConnectionStrings:File", "Nacos:Enabled", "File:Worker:Groups:UploadMerge", .. configuration];
        foreach (var key in keys)
            if (_environment.Settings[key] is { } value) start.Environment[key.Replace(":", "__")] = value;
        return Process.Start(start)!;
    }

    protected virtual Task MigrateAsync() => DbMigrator.Bootstrap.RunAsync(_environment.Settings, "file");

    protected virtual Task ConfigureStorageAsync() => Task.CompletedTask;

    public virtual async Task InitializeAsync()
    {
        await _environment.StartPostgreSqlAsync();
        var settings = _environment.Settings;
        settings["ConnectionStrings:File"] = settings["ConnectionStrings:Default"];
        settings["File:DiskRoot"] = _root.FullName;
        settings["File:AllowAnonymousUpload"] = "true";
        settings["Nacos:Enabled"] = "false";
        await MigrateAsync();
        await ConfigureStorageAsync();
        settings["Issuer"] = "https://auth.example.test/";
        var api = await StartApiAsync();
        _client = api.GetTestClient();
        _services = api.Services;
    }

    protected virtual void ConfigureApi(IServiceCollection services)
    {
    }

    protected async Task<WebApplication> StartApiAsync()
    {
        var api = await FileHost.CreateAsync(["--environment", "Testing"], _environment.Settings, web =>
            web.UseTestServer().ConfigureServices(services =>
            {
                services.AddHttpClient("Issuer").ConfigurePrimaryHttpMessageHandler(() => new SessionEndpoint());
                ConfigureApi(services);
            }));
        await _environment.StartHostAsync(api);
        return api;
    }

    public async Task DisposeAsync()
    {
        _client?.Dispose();
        await _environment.DisposeAsync();
        _root.Delete(true);
    }
}
