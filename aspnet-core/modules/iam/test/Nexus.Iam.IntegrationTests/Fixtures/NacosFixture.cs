using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Docker.DotNet.Models;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Configuration;
using Testcontainers.PostgreSql;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

public sealed class NacosFixture : IAsyncLifetime
{
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromMinutes(5);
    private const string NamespaceId = "dev";
    private const string Group = "NEXUS";
    private const string DataId = "iam-api.json";
    private const string Target = $"config?namespaceId={NamespaceId}&groupName={Group}&dataId={DataId}";
    private const string Reader = "iam-reader";
    private const string Role = "iam-read";
    private readonly PostgreSqlContainer _postgres = CreateDatabase();
    private readonly IContainer _nacos = new ContainerBuilder()
        .WithImage("nacos/nacos-server:v3.2.4")
        .WithEnvironment("MODE", "standalone")
        .WithEnvironment("FUNCTION_MODE", "config")
        .WithEnvironment("NACOS_DEPLOYMENT_TYPE", "server")
        .WithEnvironment("JVM_XMS", "256m")
        .WithEnvironment("JVM_XMN", "128m")
        // 隔离 Derby 数据目录，并为首次创建系统表预留连接时间。
        .WithTmpfsMount("/home/nacos/data")
        .WithEnvironment("JAVA_OPT_EXT",
            "-XX:TieredStopAtLevel=1 -XX:ActiveProcessorCount=2 -Ddb.pool.config.connection-timeout=300000")
        .WithEnvironment("NACOS_AUTH_ENABLE", "true")
        .WithEnvironment("NACOS_AUTH_TOKEN", Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)))
        .WithEnvironment("NACOS_AUTH_IDENTITY_KEY", Guid.NewGuid().ToString("N"))
        .WithEnvironment("NACOS_AUTH_IDENTITY_VALUE", Guid.NewGuid().ToString("N"))
        .WithPortBinding(8848, true)
        .WithCreateParameterModifier(p => p.HostConfig.PortBindings["8848/tcp"].Single().HostIP = "127.0.0.1")
        .Build();
    private readonly HttpClient _publisher = CreateClient();
    private readonly string _password = Guid.NewGuid().ToString("N");

    public NacosFixture()
    {
    }

    private static PostgreSqlContainer CreateDatabase() =>
        new PostgreSqlBuilder().WithImage("postgres:16-alpine")
            .WithTmpfsMount("/var/lib/postgresql/data")
            .Build();

    private static HttpClient CreateClient() => new HttpClient(new HttpClientHandler
    {
        UseProxy = false, AllowAutoRedirect = false, UseCookies = false
    }) { Timeout = Timeout.InfiniteTimeSpan };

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
        settings["Nacos:TimeoutSeconds"] = "180";
        return settings;
    }

    public Task InitializeAsync() => Task.WhenAll(
        IamDatabase.StartAsync(_postgres, new ConfigurationBuilder().AddInMemoryCollection().Build()),
        PrepareNacosAsync());

    private async Task PrepareNacosAsync()
    {
        await _nacos.StartAsync();
        await WaitForServerAsync();
        using var timeout = new CancellationTokenSource(OperationTimeout);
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

    private async Task WaitForServerAsync()
    {
        var minutes = int.TryParse(Environment.GetEnvironmentVariable("NEXUS_NACOS_WAIT_MINUTES"), out var value)
            && value > 0 ? value : 5;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(minutes));
        var ct = timeout.Token;
        using var configuration = TestcontainersSettings.OS.DockerEndpointAuthConfig
            .GetDockerClientConfiguration(Guid.Empty);
        using var docker = configuration.CreateClient();
        while (true)
        {
            try
            {
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(ct);
                attempt.CancelAfter(TimeSpan.FromSeconds(15));
                using var response = await _publisher.GetAsync(ServerUrl + "/v3/admin/core/state/readiness", attempt.Token);
                if (response.IsSuccessStatusCode) return;
            }
            catch (Exception error) when (!ct.IsCancellationRequested &&
                error is HttpRequestException or OperationCanceledException)
            {
                // Docker 提前映射端口，连接可能被拒绝，也可能在 HTTP 服务就绪前挂起。
            }
            var container = await docker.Containers.InspectContainerAsync(_nacos.Id, ct);
            if (!container.State.Running)
                throw new InvalidOperationException($"Nacos exited during startup (exit code {container.State.ExitCode}).");
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
        }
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
        using var timeout = new CancellationTokenSource(OperationTimeout);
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
        using var timeout = new CancellationTokenSource(OperationTimeout);
        var ct = timeout.Token;
        using var reader = CreateClient();
        using var anonymous = await reader.GetAsync(ServerUrl + "/v3/client/cs/" + Target, ct);
        Assert.Equal(HttpStatusCode.Forbidden, anonymous.StatusCode);
        reader.DefaultRequestHeaders.Authorization = await LoginAsync(reader, Reader, _password, ct);
        using var response = await reader.DeleteAsync(ServerUrl + "/v3/admin/cs/" + Target, ct);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    internal async Task DeleteAsync()
    {
        using var timeout = new CancellationTokenSource(OperationTimeout);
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

    private static async Task ReleaseDatabaseAsync(PostgreSqlContainer database)
    {
        try
        {
            if (database.State != TestcontainersStates.Running) return;
            using var timeout = new CancellationTokenSource(OperationTimeout);
            using var configuration = TestcontainersSettings.OS.DockerEndpointAuthConfig
                .GetDockerClientConfiguration(Guid.Empty);
            using var docker = configuration.CreateClient();
            docker.DefaultTimeout = OperationTimeout;
            // 高负载时 Docker 可能在 PostgreSQL 完成停机前返回，确认退出再删除容器。
            await docker.Containers.StopContainerAsync(database.Id,
                new ContainerStopParameters { WaitBeforeKillSeconds = 180 }, timeout.Token);
            await docker.Containers.WaitContainerAsync(database.Id, timeout.Token);
        }
        finally
        {
            await database.DisposeAsync();
        }
    }

    private async Task ReleaseNacosAsync()
    {
        try
        {
            await _nacos.StopAsync();
        }
        finally
        {
            await _nacos.DisposeAsync();
        }
    }

    public Task DisposeAsync()
    {
        _publisher.Dispose();
        return Task.WhenAll(ReleaseNacosAsync(), ReleaseDatabaseAsync(_postgres));
    }
}
