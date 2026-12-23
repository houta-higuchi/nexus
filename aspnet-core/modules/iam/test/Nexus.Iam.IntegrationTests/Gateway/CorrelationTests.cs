using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Net.Security;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nexus.Iam.Auditing;
using Nexus.Iam.HttpApi.Host;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Integration.TestBase.Fixtures;
using Xunit;
using GatewayHost = Nexus.WebGateway.WebGateway;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class CorrelationTests
{
    public CorrelationTests()
    {
    }

    [Fact]
    public async Task Proxy_uses_its_client_certificate_and_keeps_a_single_response_id()
    {
        using var server = Certificate("api");
        using var gateway = Certificate("gateway");
        await using var hosts = new TestEnvironment();
        var builder = WebApplication.CreateBuilder();
        ConfigureListener(builder.WebHost, server, gateway);
        var target = builder.Build();
        const string header = "X-Correlation-Id";
        target.MapGet("/probe", (HttpContext context) =>
        {
            context.Response.Headers.Append(header, "downstream");
            return context.Request.Headers[header].ToString();
        });
        await hosts.StartHostAsync(target);

        var settings = hosts.Settings;
        settings["Issuer"] = "https://auth.example.org/";
        settings["IAM:Home"] = "https://iam.example.org/";
        settings["IAM:Secret"] = Guid.NewGuid().ToString("N");
        settings["ConnectionStrings:Redis"] = "127.0.0.1:1,connectRetry=0,connectTimeout=500";
        // Only this test route skips session lookup. The IAM scenario below exercises the protected route.
        var proxy = await StartGatewayAsync(hosts, target, server, gateway,
            web => web.ConfigureServices(services =>
            {
                services.PostConfigure<AuthenticationOptions>(options => options.DefaultScheme = null);
                services.PostConfigure<OpenIdConnectOptions>("oidc", options => options.EventsType = null);
            }),
            app => app.MapForwarder("/probe", target.Urls.Single()));
        using var client = proxy.GetTestClient();
        client.BaseAddress = new Uri(settings["IAM:Home"]!);
        var forged = Guid.NewGuid().ToString("N");
        client.DefaultRequestHeaders.Add(header, forged);
        using var response = await client.GetAsync("/probe");
        response.EnsureSuccessStatusCode();
        var id = Assert.Single(response.Headers.GetValues(header));
        Assert.NotEqual(forged, id);
        Assert.Equal(id, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Gateway_replaces_external_id_and_mutual_TLS_links_it_to_the_IAM_denial()
    {
        await using var admin = new AdminFixture();
        await admin.StartAsync();
        await admin.GrantAsync("IAM.Audit");
        using var reader = (await admin.LoginAsync()).Api;
        var token = reader.DefaultRequestHeaders.Authorization!;
        var accessToken = Assert.IsType<string>(token.Parameter);
        using var auth = admin.Auth();
        auth.DefaultRequestHeaders.Authorization = token;
        var user = await auth.GetFromJsonAsync<JsonElement>("/auth/session?application=IAM");

        using var server = Certificate("api");
        using var gateway = Certificate("gateway");
        await using var hosts = new TestEnvironment();
        await hosts.StartRedisAsync();
        var apiSettings = new ConfigurationBuilder().AddConfiguration(admin.Settings)
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Nexus:Web:TrustedClientCertificateSha256"] = gateway.GetCertHashString(HashAlgorithmName.SHA256)
            }).Build();
        var apiLog = new RequestLog();
        var gatewayLog = new RequestLog();
        var api = await IamHost.CreateAsync(["--environment=Testing"], apiSettings, web =>
        {
            web.ConfigureLogging(log => apiLog.AddTo(log));
            ConfigureListener(web, server, gateway);
            web.ConfigureServices(s => s.AddHttpClient("Issuer").ConfigurePrimaryHttpMessageHandler(admin.IssuerHandler));
        });
        await hosts.StartHostAsync(api);
        var settings = hosts.Settings;
        settings["Issuer"] = admin.Settings["Issuer"];
        settings["IAM:Home"] = admin.Settings["IAM:Home"];
        settings["IAM:Secret"] = admin.Settings["IAM:Secret"];
        var proxy = await StartGatewayAsync(hosts, api, server, gateway,
            web => web.ConfigureLogging(log => gatewayLog.AddTo(log)).ConfigureServices(services =>
                services.ConfigureAll<OpenIdConnectOptions>(options => options.BackchannelHttpHandler = admin.IssuerHandler())),
            app =>
            {
                // A test-only sign-in endpoint issues a real Redis ticket for the AuthServer access token.
                app.MapGet("/test/sign-in", async (HttpContext context) =>
                {
                    var properties = new AuthenticationProperties();
                    properties.StoreTokens([
                        new AuthenticationToken { Name = "access_token", Value = accessToken },
                        new AuthenticationToken { Name = "expires_at", Value = DateTimeOffset.UtcNow.AddMinutes(5).ToString("O") }
                    ]);
                    var claims = new ClaimsIdentity([
                        new Claim("sub", user.GetProperty("sub").GetString()!),
                        new Claim("sid", Guid.NewGuid().ToString())
                    ], "session");
                    await context.SignInAsync("session", new ClaimsPrincipal(claims), properties);
                });
            });

        using var client = proxy.GetTestClient();
        client.BaseAddress = new Uri(settings["IAM:Home"]!);
        using var login = await client.GetAsync("/test/sign-in");
        login.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Add("Cookie", login.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        const string header = "X-Correlation-Id";
        var forged = Guid.NewGuid().ToString("N");
        client.DefaultRequestHeaders.Add(header, forged);
        using var denied = await client.GetAsync("/api/iam/sessions?key=private-query");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var id = Assert.Single(denied.Headers.GetValues(header));
        Assert.NotEqual(forged, id);
        var rows = await reader.GetFromJsonAsync<AuditRowDto[]>("/api/iam/audit");
        foreach (var log in new[] { apiLog, gatewayLog })
        {
            Assert.Single(log.Messages, line => line.Contains(id) && line.Contains("403"));
            Assert.DoesNotContain(log.Messages, line => line.Contains(forged) || line.Contains("private-query")
                || line.Contains(accessToken));
        }
        Assert.Equal(id, Assert.Single(rows!, row => row.Action == "SessionQueryDenied").RequestId);
    }

    private static void ConfigureListener(IWebHostBuilder web, X509Certificate2 server, X509Certificate2 gateway)
    {
        web.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listener =>
            listener.UseHttps(new HttpsConnectionAdapterOptions
            {
                ServerCertificate = server,
                ClientCertificateMode = ClientCertificateMode.RequireCertificate,
                ClientCertificateValidation = (peer, _, _) => peer.Equals(gateway)
            })));
    }

    private static async Task<WebApplication> StartGatewayAsync(TestEnvironment hosts, WebApplication api,
        X509Certificate2 server, X509Certificate2 gateway, Action<IWebHostBuilder> configure, Action<WebApplication> map)
    {
        var settings = hosts.Settings;
        settings["IAM:Api"] = api.Urls.Single();
        var file = Path.GetTempFileName();
        try
        {
            var password = Guid.NewGuid().ToString("N");
            await File.WriteAllBytesAsync(file, gateway.Export(X509ContentType.Pfx, password));
            settings["IAM:ApiClientCertificate"] = file;
            settings["IAM:ApiClientCertificatePassword"] = password;
            var proxy = await GatewayHost.CreateAsync(["--environment=Testing"], settings, web =>
            {
                web.UseTestServer().ConfigureServices(services =>
                    services.Configure<SslClientAuthenticationOptions>("Nexus.Bff.Api", options =>
                        options.RemoteCertificateValidationCallback = (_, peer, _, _) => server.Equals(peer)));
                configure(web);
            });
            map(proxy);
            await hosts.StartHostAsync(proxy);
            return proxy;
        }
        finally
        {
            File.Delete(file);
        }
    }

    private sealed class RequestLog : ILoggerProvider, ILogger
    {
        public readonly ConcurrentQueue<string> Messages = new ConcurrentQueue<string>();

        public void AddTo(ILoggingBuilder builder)
        {
            builder.AddProvider(this)
                .AddFilter("Nexus.AspNetCore", LogLevel.Information)
                .AddFilter("Yarp", LogLevel.Information);
        }

        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Enqueue(formatter(state, exception) + exception);

        public void Dispose()
        {
        }
    }

    private static X509Certificate2 Certificate(string name)
    {
        using var key = ECDsa.Create();
        var request = new CertificateRequest("CN=" + name, key, HashAlgorithmName.SHA256);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
    }
}
