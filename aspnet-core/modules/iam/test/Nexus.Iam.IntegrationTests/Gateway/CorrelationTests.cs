using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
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
        using var auth = admin.Auth();
        await admin.LoginSessionAsync(auth, "reader");
        var issuer = new SessionRequests(admin.IssuerHandler());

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
            web.ConfigureServices(s => s.AddHttpClient("Issuer").ConfigurePrimaryHttpMessageHandler(() => issuer));
        });
        await hosts.StartHostAsync(api);
        var settings = hosts.Settings;
        settings["Issuer"] = admin.Settings["Issuer"];
        settings["IAM:Home"] = admin.Settings["IAM:Home"];
        settings["IAM:Secret"] = admin.Settings["IAM:Secret"];
        var proxy = await StartGatewayAsync(hosts, api, server, gateway,
            web => web.ConfigureLogging(log => gatewayLog.AddTo(log)).ConfigureServices(services =>
                services.ConfigureAll<OpenIdConnectOptions>(options => options.BackchannelHttpHandler = admin.IssuerHandler())));
        using var client = proxy.GetTestClient();
        client.BaseAddress = new Uri(settings["IAM:Home"]!);
        var ticket = await GatewayLogin.SignInAsync(client, auth, "iam-web");
        client.DefaultRequestHeaders.Add("Cookie", ticket);
        const string header = "X-Correlation-Id";
        var forged = Guid.NewGuid().ToString("N");
        client.DefaultRequestHeaders.Add(header, forged);
        using var denied = await client.GetAsync("/api/iam/sessions?key=private-query");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var id = Assert.Single(denied.Headers.GetValues(header));
        Assert.NotEqual(forged, id);
        var accessToken = Assert.IsType<string>(issuer.AccessToken);
        Assert.NotEmpty(accessToken);
        var rows = await client.GetFromJsonAsync<AuditRowDto[]>("/api/iam/audit?requestId=" + id);
        var row = Assert.Single(rows!);
        Assert.Equal("SessionQueryDenied", row.Action);
        Assert.Equal(id, row.RequestId);
        var recent = await client.GetFromJsonAsync<AuditRowDto[]>("/api/iam/audit");
        Assert.Equal(row.Id, Assert.Single(recent!, item => item.Action == "SessionQueryDenied").Id);
        Assert.Empty((await client.GetFromJsonAsync<AuditRowDto[]>("/api/iam/audit?requestId=" + forged))!);
        foreach (var log in new[] { apiLog, gatewayLog })
        {
            Assert.Single(log.Messages, line => line.Contains(id) && line.Contains("403"));
            Assert.DoesNotContain(log.Messages, line => line.Contains(forged) || line.Contains("private-query")
                || line.Contains(accessToken) || line.Contains(ticket));
        }
        var incoming = gatewayLog.Trace(id);
        var downstream = apiLog.Trace(id);
        Assert.Equal(incoming.TraceId, downstream.TraceId);
        Assert.NotEqual(incoming.SpanId, downstream.SpanId);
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
        X509Certificate2 server, X509Certificate2 gateway, Action<IWebHostBuilder> configure, Action<WebApplication>? map = null)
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
            map?.Invoke(proxy);
            await hosts.StartHostAsync(proxy);
            return proxy;
        }
        finally
        {
            File.Delete(file);
        }
    }

    private sealed class SessionRequests : DelegatingHandler
    {
        public string? AccessToken;

        public SessionRequests(HttpMessageHandler inner) : base(inner)
        {
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            AccessToken = request.Headers.Authorization?.Parameter;
            return base.SendAsync(request, ct);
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
        private readonly ConcurrentQueue<IReadOnlyList<KeyValuePair<string, object?>>> _requests =
            new ConcurrentQueue<IReadOnlyList<KeyValuePair<string, object?>>>();

        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Messages.Enqueue(formatter(state, exception) + exception);
            if (state is IReadOnlyList<KeyValuePair<string, object?>> values && values.Any(v => v.Key == "StatusCode"))
                _requests.Enqueue(values);
        }

        public (ActivityTraceId TraceId, ActivitySpanId SpanId) Trace(string id)
        {
            var request = Assert.Single(_requests, r => r.Any(v => v.Key == "CorrelationId" && Equals(v.Value, id)));
            var fields = request.ToDictionary();
            Assert.Equal(403, fields["StatusCode"]);
            var trace = Assert.IsType<ActivityTraceId>(fields["TraceId"]);
            var span = Assert.IsType<ActivitySpanId>(fields["SpanId"]);
            Assert.NotEqual(default, trace);
            Assert.NotEqual(default, span);
            return (trace, span);
        }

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
