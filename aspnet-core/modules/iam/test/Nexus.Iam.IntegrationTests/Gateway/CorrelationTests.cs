using Google.Protobuf;
using Nexus.TestBase.Logging;
using Nexus.Integration.TestBase.Observability;
using Nexus.Observability.Protocol;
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
    public async Task Proxy_uses_its_client_certificate_and_keeps_a_single_response_idAsync()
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
    public void Replay_omits_only_log_batches_without_records()
    {
        var batch = new Logs { Resources = { new ResourceLogs { Scopes = { new ScopeLogs() } } } };
        Assert.True(IsEmptyLogBatch("/v1/logs", batch.ToByteArray()));
        Assert.False(IsEmptyLogBatch("/v1/traces", []));
        Assert.False(IsEmptyLogBatch("/v1/metrics", []));
        batch.Resources.Add(new ResourceLogs { Scopes = { new ScopeLogs { Logs = { new OtlpLog() } } } });
        Assert.False(IsEmptyLogBatch("/v1/logs", batch.ToByteArray()));
    }

    // 模板过滤后可只剩资源和作用域。保留所有含记录的原始批次。
    private static bool IsEmptyLogBatch(string path, byte[] data) => path == "/v1/logs" &&
        !Logs.Parser.ParseFrom(data).Resources.SelectMany(resource => resource.Scopes).Any(scope => scope.Logs.Count > 0);

    [Fact]
    public async Task Gateway_replaces_external_id_and_mutual_TLS_links_it_to_the_IAM_denialAsync()
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        var suffix = Environment.GetEnvironmentVariable("NEXUS_IAM_SUFFIX") ?? "";
        var (responses, secrets) = await RunWorkloadAsync(receiver, suffix);
        // 所有宿主已停止，包含最后一批日志、指标和追踪。先查原始出口，再原样交给隔离 Collector。
        Assert.NotEmpty(receiver.Records);
        Assert.NotEmpty(receiver.Instruments);
        foreach (var payload in receiver.Payloads)
            foreach (var value in secrets)
                Assert.False(payload.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(value)) >= 0);

        if (Environment.GetEnvironmentVariable("NEXUS_IAM_RESPONSES") is not { } output) return;
        var endpoint = new Uri(Environment.GetEnvironmentVariable("NEXUS_IAM_OTLP")!);
        Assert.True(endpoint.IsLoopback);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        using var collector = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false });
        foreach (var (path, data) in receiver.Requests)
        {
            if (IsEmptyLogBatch(path, data)) continue;
            using var content = new ByteArrayContent(data);
            content.Headers.ContentType = new("application/x-protobuf");
            using var result = await collector.PostAsync(new Uri(endpoint, path), content, timeout.Token);
            result.EnsureSuccessStatusCode();
        }
        await System.IO.File.WriteAllTextAsync(output, System.Text.Json.JsonSerializer.Serialize(responses), timeout.Token);
    }

    private static async Task<(Dictionary<string, string> Responses, string[] Secrets)> RunWorkloadAsync(
        OtlpReceiver receiver, string suffix)
    {
        using var gatewayPeer = Certificate("gateway-issuer");
        using var apiPeer = Certificate("api-issuer");
        await using var admin = new AdminFixture();
        var authSettings = new ConfigurationManager();
        receiver.Configure(authSettings, "nexus-auth-server" + suffix);
        const string pins = "Nexus:Web:TrustedTraceClientCertificates:";
        authSettings[pins + "0"] = gatewayPeer.GetCertHashString(HashAlgorithmName.SHA256);
        authSettings[pins + "1"] = apiPeer.GetCertHashString(HashAlgorithmName.SHA256);
        var callback = new BrowserFixture.DelayedLogout();
        await admin.StartAsync(authOverrides: authSettings, logout: callback);
        await admin.GrantAsync("IAM.Audit");
        using var auth = admin.Auth();
        const string spoof = "00-11111111111111111111111111111111-2222222222222222-00";
        auth.DefaultRequestHeaders.Add("traceparent", spoof);
        auth.DefaultRequestHeaders.Add("baggage", "key=private-baggage");
        await admin.LoginSessionAsync(auth, "reader");
        var issuer = new SessionRequests(admin.IssuerHandler(apiPeer));

        using var server = Certificate("api");
        using var gateway = Certificate("gateway");
        await using var hosts = new TestEnvironment();
        await hosts.StartRedisAsync();
        var apiOverrides = new ConfigurationManager();
        var credential = GatewayLogin.ConfigureCredential(apiOverrides);
        receiver.Configure(apiOverrides, "nexus-iam-api" + suffix);
        apiOverrides["Nexus:Web:TrustedClientCertificateSha256"] = gateway.GetCertHashString(HashAlgorithmName.SHA256);
        var apiSettings = new ConfigurationBuilder().AddConfiguration(admin.Settings).AddConfiguration(apiOverrides).Build();
        var apiLog = new CapturedLogs();
        var gatewayLog = new CapturedLogs();
        var api = await IamHost.CreateAsync(["--environment=Testing"], apiSettings, web =>
        {
            web.ConfigureLogging(log => Capture(log, apiLog));
            ConfigureListener(web, server, gateway);
            web.ConfigureServices(s => s.AddHttpClient("Issuer").ConfigurePrimaryHttpMessageHandler(() => issuer));
        });
        await hosts.StartHostAsync(api);
        var settings = hosts.Settings;
        receiver.Configure(settings, "nexus-iam-gateway" + suffix);
        settings["Issuer"] = admin.Settings["Issuer"];
        settings["IAM:Home"] = admin.Settings["IAM:Home"];
        settings["IAM:GatewayCredential"] = credential;
        settings["IAM:Secret"] = admin.Settings["IAM:Secret"];
        var proxy = await StartGatewayAsync(hosts, api, server, gateway,
            web => web.ConfigureLogging(log => Capture(log, gatewayLog)).ConfigureServices(services =>
                services.ConfigureAll<OpenIdConnectOptions>(options => options.BackchannelHttpHandler = admin.IssuerHandler(gatewayPeer))));
        using var client = proxy.GetTestClient();
        client.BaseAddress = new Uri(settings["IAM:Home"]!);
        client.DefaultRequestHeaders.Add("traceparent", spoof);
        client.DefaultRequestHeaders.Add("tracestate", "vendor=private-state");
        client.DefaultRequestHeaders.Add("baggage", "key=private-baggage");
        var ticket = await GatewayLogin.SignInAsync(client, auth, "iam-web");
        client.DefaultRequestHeaders.Add("Cookie", ticket);
        const string header = "X-Correlation-Id";
        // 仍为有效格式。随后把它作为数据库查询参数，便于平台识别泄漏。
        var forged = "acce55deed" + Guid.NewGuid().ToString("N")[10..];
        client.DefaultRequestHeaders.Add(header, forged);
        using var denied = await client.GetAsync("/api/iam/sessions?key=private-query");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var id = Assert.Single(denied.Headers.GetValues(header));
        Assert.NotEqual(forged, id);
        var accessToken = Assert.IsType<string>(issuer.AccessToken);
        Assert.NotEmpty(accessToken);
        using var allowed = await client.GetAsync("/api/iam/audit?requestId=" + id);
        allowed.EnsureSuccessStatusCode();
        var allowedId = Assert.Single(allowed.Headers.GetValues(header));
        var success = Trace(gatewayLog, allowedId, 200);
        var rows = await allowed.Content.ReadFromJsonAsync<AuditRowDto[]>();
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
        var incoming = Trace(gatewayLog, id);
        var downstream = Trace(apiLog, id);
        Assert.Equal(incoming.TraceId, downstream.TraceId);
        Assert.NotEqual(incoming.SpanId, downstream.SpanId);
        Assert.NotEqual(incoming.TraceId, success.TraceId);

        issuer.Fail = true;
        using var outage = await client.GetAsync("/api/iam/audit");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, outage.StatusCode);
        Assert.True(outage.Headers.CacheControl?.NoStore);
        using var logout = new HttpRequestMessage(HttpMethod.Post, "/auth/session?application=IAM")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["action"] = "logout" })
        };
        logout.Headers.Authorization = new("Bearer", accessToken);
        using var ended = await auth.SendAsync(logout);
        Assert.Equal(HttpStatusCode.NoContent, ended.StatusCode);
        var notification = Assert.Single(callback.Messages);
        Assert.False(callback.HasTraceContext);
        var token = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(notification.Value)["logout_token"].Single()!;
        Assert.NotEmpty(token);

        await VerifyAsync(incoming.TraceId, incoming.SpanId, 403);
        await VerifyAsync(success.TraceId, success.SpanId, 200);
        Assert.Contains(Spans("nexus-auth-server"), s => s.Kind == 2 && s.ParentSpanId.IsEmpty);
        Assert.DoesNotContain(receiver.Spans, s => Convert.ToHexString(s.TraceId.Span) == "11111111111111111111111111111111");
        return (new Dictionary<string, string>
        {
            ["denied"] = id,
            ["allowed"] = allowedId,
            ["outage"] = Assert.Single(outage.Headers.GetValues(header)),
            ["logout"] = Assert.Single(ended.Headers.GetValues(header))
        }, [credential, accessToken, token, ticket.Split('=', 2)[1], forged, admin.Password, settings["IAM:Secret"]!,
            "private-query", "private-state", "private-baggage", "private-issuer", "iam-web:ticket:", "iam-web:session:"]);

        IEnumerable<OtlpSpan> Spans(string service) => receiver.Traces
            .Where(r => r.Resource.Attributes.Any(a => a.Key == "service.name" && a.Value.Text == service + suffix))
            .SelectMany(r => r.Scopes).SelectMany(s => s.Spans);

        async Task VerifyAsync(ActivityTraceId traceId, ActivitySpanId root, int status)
        {
            bool Matches(OtlpSpan s) => Convert.ToHexStringLower(s.TraceId.Span) == traceId.ToString();
            // The denied request loads the directory and asks for a decision. The allowed request
            // reuses the directory, asks for a fresh decision and reaches the business endpoint.
            const int expectedProxies = 2;
            var expectedSessions = status == 403 ? 2 : 3;
            // Each service exports its own batches. The gateway can arrive after both downstream services.
            bool Complete()
            {
                var gateway = Spans("nexus-iam-gateway").Where(Matches).ToArray();
                return gateway.Any(s => s.Kind == 2) &&
                    gateway.Count(s => s.Name == "http.proxy") >= expectedProxies &&
                    gateway.Any(s => s.Name == "http.oidc") &&
                    Spans("nexus-iam-api").Count(s => Matches(s) && s.Kind == 2) >= expectedProxies &&
                    Spans("nexus-iam-api").Count(s => Matches(s) && s.Name == "http.client") >= expectedSessions - 1 &&
                    Spans("nexus-auth-server").Count(s => Matches(s) && s.Kind == 2) >= expectedSessions;
            }

            await receiver.WaitAsync(Complete, 45);
            var gatewaySpans = Spans("nexus-iam-gateway").Where(Matches).ToArray();
            var apiSpans = Spans("nexus-iam-api").Where(Matches).ToArray();
            var sessions = Spans("nexus-auth-server").Where(s => Matches(s) && s.Kind == 2).ToArray();
            var entry = Assert.Single(gatewaySpans, s => s.Kind == 2);
            Assert.Empty(entry.ParentSpanId);
            Assert.Equal(root.ToString(), Convert.ToHexStringLower(entry.SpanId.Span));
            var proxies = gatewaySpans.Where(s => s.Name == "http.proxy" && s.ParentSpanId == entry.SpanId).ToArray();
            var arrivals = apiSpans.Where(s => s.Kind == 2).ToArray();
            Assert.Equal(expectedProxies, proxies.Length);
            Assert.Equal(expectedProxies, arrivals.Length);
            Assert.All(proxies, proxy => Assert.Single(arrivals, arrival => arrival.ParentSpanId == proxy.SpanId));
            Assert.Equal(status, Assert.Single(entry.Attributes, a => a.Key == "http.response.status_code").Value.Integer);
            Assert.Equal(status == 403 ? 1 : 0, arrivals.Count(s =>
                Assert.Single(s.Attributes, a => a.Key == "http.response.status_code").Value.Integer == 403));
            var oidc = Assert.Single(gatewaySpans, s => s.Name == "http.oidc" && s.ParentSpanId == entry.SpanId);
            Assert.Equal(expectedSessions, sessions.Length);
            Assert.Single(sessions, s => s.ParentSpanId == oidc.SpanId);
            var issuers = apiSpans.Where(s => s.Name == "http.client").ToArray();
            Assert.Equal(expectedSessions - 1, issuers.Length);
            Assert.All(issuers, issuer =>
            {
                Assert.Single(arrivals, arrival => arrival.SpanId == issuer.ParentSpanId);
                Assert.Single(sessions, s => s.ParentSpanId == issuer.SpanId);
            });
        }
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
            await System.IO.File.WriteAllBytesAsync(file, gateway.Export(X509ContentType.Pfx, password));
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
            System.IO.File.Delete(file);
        }
    }

    private sealed class SessionRequests : DelegatingHandler
    {
        public string? AccessToken;
        public bool Fail;

        public SessionRequests(HttpMessageHandler inner) : base(inner)
        {
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (Fail) throw new HttpRequestException("private-issuer");
            AccessToken = request.Headers.Authorization?.Parameter;
            return base.SendAsync(request, ct);
        }
    }

    private static void Capture(ILoggingBuilder builder, CapturedLogs logs)
    {
        builder.AddProvider(logs)
            .AddFilter("Nexus.AspNetCore", LogLevel.Information)
            .AddFilter("Yarp", LogLevel.Information);
    }

    private static (ActivityTraceId TraceId, ActivitySpanId SpanId) Trace(CapturedLogs logs, string id, int status = 403)
    {
        var request = Assert.Single(logs.Records, record => record.Any(v => v.Key == "StatusCode" && Equals(v.Value, status)) &&
            record.Any(v => v.Key == "CorrelationId" && Equals(v.Value, id)));
        var fields = request.ToDictionary();
        Assert.Equal(status, fields["StatusCode"]);
        var trace = Assert.IsType<ActivityTraceId>(fields["TraceId"]);
        var span = Assert.IsType<ActivitySpanId>(fields["SpanId"]);
        Assert.NotEqual(default, trace);
        Assert.NotEqual(default, span);
        return (trace, span);
    }

    private static X509Certificate2 Certificate(string name)
    {
        using var key = ECDsa.Create();
        var request = new CertificateRequest("CN=" + name, key, HashAlgorithmName.SHA256);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
    }
}
