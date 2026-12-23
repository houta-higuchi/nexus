using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Configuration;
using Testcontainers.PostgreSql;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

public sealed class NacosFixture : IAsyncLifetime
{
    private const string NamespaceId = "dev";
    private const string Group = "NEXUS";
    private const string DataId = "iam-api.json";
    private const string Target = $"config?namespaceId={NamespaceId}&groupName={Group}&dataId={DataId}";
    private const string Reader = "iam-reader";
    private const string Role = "iam-read";
    private readonly PostgreSqlContainer _postgres = IamDatabase.Create();
    private readonly IContainer _nacos = new ContainerBuilder()
        .WithImage("nacos/nacos-server:v3.2.4")
        .WithEnvironment("MODE", "standalone")
        .WithEnvironment("FUNCTION_MODE", "config")
        .WithEnvironment("NACOS_DEPLOYMENT_TYPE", "server")
        .WithEnvironment("JVM_XMS", "256m")
        .WithEnvironment("JVM_XMN", "128m")
        .WithEnvironment("JAVA_OPT_EXT", "-XX:TieredStopAtLevel=1 -XX:ActiveProcessorCount=2")
        .WithEnvironment("NACOS_AUTH_ENABLE", "true")
        .WithEnvironment("NACOS_AUTH_TOKEN", Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)))
        .WithEnvironment("NACOS_AUTH_IDENTITY_KEY", Guid.NewGuid().ToString("N"))
        .WithEnvironment("NACOS_AUTH_IDENTITY_VALUE", Guid.NewGuid().ToString("N"))
        .WithPortBinding(8848, true)
        .WithCreateParameterModifier(p => p.HostConfig.PortBindings["8848/tcp"].Single().HostIP = "127.0.0.1")
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(
            request => request.ForPort(8848).ForPath("/nacos/v3/admin/core/state/readiness")
                .UsingHttpMessageHandler(LoopbackHandler()),
            strategy => strategy.WithTimeout(TimeSpan.FromMinutes(25))))
        .Build();
    private readonly HttpClient _publisher = new HttpClient(LoopbackHandler());
    private readonly string _password = Guid.NewGuid().ToString("N");

    public NacosFixture()
    {
    }

    private static HttpClientHandler LoopbackHandler() =>
        new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false, UseCookies = false };

    private string ServerUrl
    {
        get { return $"http://127.0.0.1:{_nacos.GetMappedPublicPort(8848)}/nacos"; }
    }

    internal IConfiguration Settings()
    {
        var settings = new ConfigurationBuilder().AddInMemoryCollection().Build();
        settings["ConnectionStrings:Default"] = _postgres.GetConnectionString();
        settings["Issuer"] = "https://sso.example.org/";
        settings["Nacos:Enabled"] = "true";
        settings["Nacos:ServerUrl"] = ServerUrl;
        settings["Nacos:NamespaceId"] = NamespaceId;
        settings["Nacos:Group"] = Group;
        settings["Nacos:DataId"] = DataId;
        settings["Nacos:Username"] = Reader;
        settings["Nacos:Password"] = _password;
        return settings;
    }

    public Task InitializeAsync() => Task.WhenAll(
        IamDatabase.StartAsync(_postgres, new ConfigurationBuilder().AddInMemoryCollection().Build()),
        PrepareNacosAsync());

    private async Task PrepareNacosAsync()
    {
        await _nacos.StartAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var ct = timeout.Token;
        var admin = Guid.NewGuid().ToString("N");
        await PostAsync("auth/user/admin", new() { ["password"] = admin }, ct);
        _publisher.DefaultRequestHeaders.Authorization = await LoginAsync(_publisher, "nacos", admin, ct);
        await PostAsync("admin/core/namespace", new() { ["namespaceId"] = NamespaceId, ["namespaceName"] = "Development" }, ct);
        await PostAsync("auth/user", new() { ["username"] = Reader, ["password"] = _password }, ct);
        await PostAsync("auth/role", new() { ["username"] = Reader, ["role"] = Role }, ct);
        await PostAsync("auth/permission", new()
        {
            ["role"] = Role, ["resource"] = $"{NamespaceId}:{Group}:config/{DataId.Replace(".", "[.]")}", ["action"] = "r"
        }, ct);
    }

    private async Task<AuthenticationHeaderValue> LoginAsync(HttpClient client, string username, string password,
        CancellationToken ct)
    {
        using var body = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["username"] = username, ["password"] = password
        });
        using var response = await client.PostAsync(ServerUrl + "/v3/auth/user/login", body, ct);
        var identity = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        return new AuthenticationHeaderValue("Bearer", identity.GetProperty("accessToken").GetString());
    }

    internal async Task PublishAsync(int days, string namespaceId = NamespaceId, string group = Group,
        string dataId = DataId)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        var document = JsonSerializer.Serialize(new { Audit = new { RetentionDays = days } });
        await PostAsync("admin/cs/config", new()
        {
            ["namespaceId"] = namespaceId, ["groupName"] = group, ["dataId"] = dataId, ["type"] = "json",
            ["content"] = document
        }, ct);
        await WaitForDocumentAsync($"config?namespaceId={namespaceId}&groupName={group}&dataId={dataId}", document, ct);
    }

    internal async Task VerifyReadOnlyAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        using var reader = new HttpClient(LoopbackHandler());
        using var anonymous = await reader.GetAsync(ServerUrl + "/v3/client/cs/" + Target, ct);
        Assert.Equal(HttpStatusCode.Forbidden, anonymous.StatusCode);
        reader.DefaultRequestHeaders.Authorization = await LoginAsync(reader, Reader, _password, ct);
        using var response = await reader.DeleteAsync(ServerUrl + "/v3/admin/cs/" + Target, ct);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    internal async Task DeleteAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        using var response = await _publisher.DeleteAsync(ServerUrl + "/v3/admin/cs/" + Target, ct);
        var result = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(0, result.GetProperty("code").GetInt32());
        await WaitForDocumentAsync(Target, null, ct);
    }

    // 管理 API 返回成功时，客户端 API 可能仍能读到上一版。
    private async Task WaitForDocumentAsync(string resource, string? expected, CancellationToken ct)
    {
        while (true)
        {
            using var response = await _publisher.GetAsync(ServerUrl + "/v3/client/cs/" + resource, ct);
            if (expected == null && response.StatusCode == HttpStatusCode.NotFound) return;
            var result = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
            var current = result.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object &&
                data.TryGetProperty("content", out var content) ? content.GetString() : null;
            if (expected == null ? string.IsNullOrEmpty(current) : current == expected) return;
            await Task.Delay(200, ct);
        }
    }

    internal async Task WhileOfflineAsync(Action check)
    {
        using var configuration = TestcontainersSettings.OS.DockerEndpointAuthConfig
            .GetDockerClientConfiguration(Guid.Empty);
        using var docker = configuration.CreateClient();
        await docker.Containers.PauseContainerAsync(_nacos.Id);
        try
        {
            check();
        }
        finally
        {
            await docker.Containers.UnpauseContainerAsync(_nacos.Id);
        }
    }

    private async Task PostAsync(string path, Dictionary<string, string> fields, CancellationToken ct)
    {
        using var body = new FormUrlEncodedContent(fields);
        using var response = await _publisher.PostAsync(ServerUrl + "/v3/" + path, body, ct);
        var result = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(0, result.GetProperty("code").GetInt32());
    }

    public async Task DisposeAsync()
    {
        _publisher.Dispose();
        await _nacos.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}
