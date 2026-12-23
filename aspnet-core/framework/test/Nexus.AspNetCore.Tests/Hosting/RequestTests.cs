using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.AspNetCore.Hosting;
using Nexus.Integration.TestBase.Fixtures;
using Volo.Abp.Auditing;
using Nexus.TestBase.Logging;
using Xunit;

namespace Nexus.AspNetCore.Tests.Hosting;

public sealed class RequestTests
{
    private const string Header = "X-Correlation-Id";
    private const string Spoofed = "3165bcdf34174807857379facd23b04c";

    public RequestTests()
    {
    }

    [Theory]
    [InlineData("/success", 200)]
    [InlineData("/failure", 500)]
    public async Task Request_log_keeps_the_resolved_tenant_after_scope_exitAsync(string path, int status)
    {
        await using var fixture = new TestEnvironment();
        fixture.Settings["Logging:LogLevel:Default"] = "Information";
        var logs = new CapturedLogs();
        var app = await NexusApplication.CreateAsync<NexusAspNetCoreTestsModule>([], fixture.Settings,
            web => web.UseTestServer().ConfigureLogging(log => log.AddProvider(logs)));
        app.MapGet("/success", () => Results.Ok());
        app.MapGet("/failure", IResult () => throw new InvalidOperationException());
        await fixture.StartHostAsync(app);
        using var client = app.GetTestClient();
        using var response = await client.GetAsync(path);
        Assert.Equal(status, (int)response.StatusCode);
        var id = Assert.Single(response.Headers.GetValues(Header));
        Assert.Single(logs.Messages, line => line.Contains(id) &&
            line.Contains("TenantId=" + NexusAspNetCoreTestsModule.TenantId) && line.Contains(status.ToString()));
    }

    [Theory]
    [InlineData("zh-CN", "服务器内部错误。")]
    [InlineData("en-US", "Internal server error.")]
    public async Task Unhandled_errors_follow_request_languageAsync(string language, string expected)
    {
        await using var fixture = new TestEnvironment();
        var app = await NexusApplication.CreateAsync<NexusAspNetCoreTestsModule>([], fixture.Settings,
            web => web.UseTestServer());
        app.MapGet("/failure", IResult () => throw new InvalidOperationException("private-exception"));
        await fixture.StartHostAsync(app);
        using var client = app.GetTestClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);
        using var response = await client.GetAsync("/failure");
        Assert.Equal(500, (int)response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(expected, body.GetProperty("error").GetProperty("message").GetString());
    }

    [Fact]
    public async Task External_value_is_replaced_once_for_response_log_and_auditAsync()
    {
        await using var fixture = new TestEnvironment();
        fixture.Settings["Logging:LogLevel:Default"] = "Information";
        var logs = new CapturedLogs();
        var app = await NexusApplication.CreateAsync<NexusAspNetCoreTestsModule>([], fixture.Settings,
            web => web.UseTestServer().ConfigureLogging(log => log.AddProvider(logs))
                .ConfigureServices(services => services.AddScoped<AuditProbe>()));
        app.MapPost("/items/{key}", (HttpContext context, AuditProbe handler) => handler.Read(context));
        await fixture.StartHostAsync(app);
        using var client = app.GetTestClient();
        client.DefaultRequestHeaders.Add(Header, Spoofed);
        client.DefaultRequestHeaders.Add("Cookie", "session=private-cookie");
        client.DefaultRequestHeaders.Authorization = new("Bearer", "private-token");
        using var response = await client.PostAsync("/items/42?password=private-query", new StringContent("private-content"));
        response.EnsureSuccessStatusCode();
        var id = Assert.Single(response.Headers.GetValues(Header));
        Assert.True(Guid.TryParseExact(id, "N", out _));
        Assert.NotEqual(Spoofed, id);
        Assert.Equal(id, await response.Content.ReadAsStringAsync());
        Assert.Single(logs.Messages, line => line.Contains(id) && line.Contains("/items/{key}") && line.Contains("200"));
        Assert.DoesNotContain(logs.Messages, line => line.Contains("private-"));
    }

    [Theory]
    [InlineData("/denied", 403)]
    [InlineData("/failure", 500)]
    public async Task Rejection_and_exception_keep_the_response_id_and_hide_secretsAsync(string path, int status)
    {
        await using var fixture = new TestEnvironment();
        fixture.Settings["Logging:LogLevel:Default"] = "Information";
        var logs = new CapturedLogs();
        var app = await NexusApplication.CreateAsync<NexusAspNetCoreTestsModule>([], fixture.Settings,
            web => web.UseTestServer().ConfigureLogging(log => log.AddProvider(logs)));
        app.MapGet("/denied", () => Results.StatusCode(403));
        app.MapGet("/failure", IResult () => throw new InvalidOperationException("private-exception"));
        await fixture.StartHostAsync(app);
        using var client = app.GetTestClient();
        client.DefaultRequestHeaders.Add(Header, [Spoofed, Spoofed]);
        using var response = await client.GetAsync(path + "?code=private-query");
        Assert.Equal(status, (int)response.StatusCode);
        var id = Assert.Single(response.Headers.GetValues(Header));
        Assert.True(Guid.TryParseExact(id, "N", out _));
        Assert.NotEqual(Spoofed, id);
        Assert.Single(logs.Messages, line => line.Contains(id) && line.Contains(path) && line.Contains(status.ToString()));
        Assert.DoesNotContain(logs.Messages, line => line.Contains("private-"));
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("private-", body);
        if (status == 500) Assert.Contains("\"error\"", body);
    }

    [Fact]
    public async Task Only_a_pinned_TLS_peer_can_supply_one_nonempty_correlation_valueAsync()
    {
        using var key = ECDsa.Create();
        var request = new CertificateRequest("CN=gateway", key, HashAlgorithmName.SHA256);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));
        using var other = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));
        await using var fixture = new TestEnvironment();
        fixture.Settings["Nexus:Web:TrustedClientCertificateSha256"] = certificate.GetCertHashString(HashAlgorithmName.SHA256);
        var app = await NexusApplication.CreateAsync<NexusAspNetCoreTestsModule>([], fixture.Settings, web => web.UseTestServer());
        await fixture.StartHostAsync(app);

        async Task<string> SendAsync(X509Certificate2? peer, string scheme, params string[] values)
        {
            var response = await app.GetTestServer().SendAsync(context =>
            {
                context.Request.Scheme = scheme;
                context.Connection.ClientCertificate = peer;
                context.Request.Path = "/health";
                context.Request.Method = "GET";
                context.Request.Headers[Header] = values;
            });
            return Assert.Single(response.Response.Headers[Header])!;
        }

        Assert.Equal(Spoofed, await SendAsync(certificate, "https", Spoofed));
        Assert.NotEqual(Spoofed, await SendAsync(null, "https", Spoofed));
        Assert.NotEqual(Spoofed, await SendAsync(other, "https", Spoofed));
        Assert.NotEqual(Spoofed, await SendAsync(certificate, "http", Spoofed));
        Assert.NotEqual(Spoofed, await SendAsync(certificate, "https", Spoofed, Spoofed));
        Assert.NotEqual("invalid", await SendAsync(certificate, "https", "invalid"));
        Assert.NotEqual(Guid.Empty.ToString("N"), await SendAsync(certificate, "https", Guid.Empty.ToString("N")));
    }

    private sealed class AuditProbe
    {
        private readonly IAuditingManager auditing;

        public AuditProbe(IAuditingManager auditing)
        {
            this.auditing = auditing;
        }

        public string Read(HttpContext context)
        {
            context.Response.Headers.Append(Header, "another");
            return auditing.Current?.Log.CorrelationId ?? "no-audit";
        }
    }
}
