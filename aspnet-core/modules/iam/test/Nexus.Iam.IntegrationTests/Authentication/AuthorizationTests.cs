using Nexus.Integration.TestBase.Observability;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Integration.TestBase.Fixtures;
using Nexus.TestBase.Timing;
using Volo.Abp.Data;
using Volo.Abp.Identity;
using Xunit;
using AuthHost = Nexus.AuthServer.AuthServer;
using DbBootstrap = Nexus.DbMigrator.Bootstrap;

namespace Nexus.Iam.IntegrationTests.Authentication;

public class AuthorizationTests
{
    public AuthorizationTests()
    {
    }

    [Fact]
    public async Task Only_registered_callbacks_can_receive_a_code()
    {
        await using var receiver = await OtlpReceiver.StartAsync();
        await using var environment = new TestEnvironment();
        receiver.Configure(environment.Settings, "nexus-auth-server");
        var settings = environment.Settings;
        settings["AdminPassword"] = "Z!" + Guid.NewGuid();
        settings["Issuer"] = "https://sso.example.org/";
        foreach (var code in new[] { "IAM", "File" })
        {
            settings[code + ":Home"] = $"https://{code}.example.org/";
            settings[code + ":Secret"] = Guid.NewGuid().ToString("N");
        }
        await environment.StartPostgreSqlAsync(config => DbBootstrap.RunAsync(config));
        var clock = new TestClock();
        var delayed = new BrowserFixture.DelayedLogout();
        var app = await AuthHost.CreateAsync(["--environment=Testing"], settings,
            web => web.UseTestServer().ConfigureServices(s =>
            {
                s.AddSingleton<TimeProvider>(clock);
                s.PostConfigure<Microsoft.Extensions.Http.HttpClientFactoryOptions>("logout", o =>
                    o.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = delayed));
            }));
        await environment.StartHostAsync(app);
        using var client = app.GetTestClient();
        client.BaseAddress = new Uri(settings["Issuer"]!);
        const string path = "/connect/authorize?response_type=code&scope=openid%20offline_access&state=abc&nonce=test&code_challenge_method=S256&code_challenge=E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM&client_id=iam-web&redirect_uri=https://iam.example.org/bff/callback";
        foreach (var invalid in new[] { path + "/", path.Replace("iam-web", "unknown"), path + "?extra" })
        {
            var response = await client.GetAsync(invalid);
            Assert.Null(response.Headers.Location);
            Assert.Equal(400, (int)response.StatusCode);
        }
        var challenge = await client.GetAsync(path);
        Assert.True(challenge.Headers.Location?.OriginalString.StartsWith("/login?") == true, challenge.StatusCode + await challenge.Content.ReadAsStringAsync());
        var password = "Ab!" + Guid.NewGuid();
        await LoginFixture.CreateReaderAsync(settings, password);
        var url = Uri.EscapeDataString(path);
        var context = await client.GetAsync("/auth/context?returnUrl=" + url);
        context.EnsureSuccessStatusCode();
        var data = await context.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("IAM", data.GetProperty("name").GetString());
        var cookies = context.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        client.DefaultRequestHeaders.Add("Cookie", cookies);
        Task<HttpResponseMessage> Login(string userName, string password, string returnUrl = path) =>
            client.PostAsJsonAsync("/auth/login", new { userName, password, returnUrl });
        Assert.Equal(400, (int)(await Login("reader", password)).StatusCode);
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", data.GetProperty("csrfToken").GetString());
        Assert.Equal(401, (int)(await Login("reader", "invalid")).StatusCode);
        Assert.Equal(401, (int)(await Login("unknown", password)).StatusCode);
        Assert.Equal(409, (int)(await Login("admin", settings["AdminPassword"]!)).StatusCode);
        Assert.Equal(403, (int)(await Login("reader", password, path.Replace("iam", "file"))).StatusCode);
        var login = await Login("reader", password);
        login.EnsureSuccessStatusCode();
        cookies += "; " + login.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        client.DefaultRequestHeaders.Remove("Cookie");
        client.DefaultRequestHeaders.Add("Cookie", cookies);
        var callback = (await client.GetAsync(path)).Headers.Location!;
        Assert.Equal("iam.example.org", callback.Host);
        Assert.True(QueryHelpers.ParseQuery(callback.Query).ContainsKey("code"));
        const string verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
        async Task<string> CodeAsync() =>
            QueryHelpers.ParseQuery((await client.GetAsync(path)).Headers.Location!.Query)["code"].Single()!;
        Task<HttpResponseMessage> Redeem(string code, string proof = verifier, string? secret = null) =>
            client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = "iam-web", ["client_secret"] = secret ?? settings["IAM:Secret"]!,
                ["code"] = code, ["redirect_uri"] = "https://iam.example.org/bff/callback",
                ["grant_type"] = "authorization_code", ["code_verifier"] = proof
            }));
        async Task<string> RefreshTokenAsync()
        {
            var response = await Redeem(await CodeAsync());
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("refresh_token").GetString()!;
        }
        Task<HttpResponseMessage> RefreshAsync(string token) =>
            client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = "iam-web", ["client_secret"] = settings["IAM:Secret"]!,
                ["grant_type"] = "refresh_token", ["refresh_token"] = token
            }));
        var valid = await CodeAsync();
        var tokens = await Redeem(valid);
        tokens.EnsureSuccessStatusCode();
        var body = await tokens.Content.ReadFromJsonAsync<JsonElement>();
        var access = new JsonWebToken(body.GetProperty("access_token").GetString()!);
        Assert.Equal(TimeSpan.FromMinutes(15), access.ValidTo - access.IssuedAt);
        Assert.Contains("IAM", access.Audiences);
        async Task<HttpResponseMessage> SessionAsync(string application)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/auth/session?application=" + application);
            request.Headers.Authorization = new("Bearer", body.GetProperty("access_token").GetString());
            return await client.SendAsync(request);
        }
        Assert.Equal(401, (int)(await SessionAsync("File")).StatusCode);
        var session = await (await SessionAsync("IAM")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("IAM.Access", session.GetProperty("permissions").EnumerateArray().Single().GetString());
        Assert.True(body.TryGetProperty("refresh_token", out var refresh));
        var jwt = new JsonWebToken(body.GetProperty("id_token").GetString()!);
        Assert.Equal("test", jwt.GetClaim("nonce").Value);
        Assert.Equal("reader", jwt.GetClaim("name").Value);
        Assert.NotEmpty(jwt.GetClaim("sid").Value);
        Assert.Equal(400, (int)(await Redeem(valid)).StatusCode);
        Assert.Equal(400, (int)(await Redeem(await CodeAsync(), verifier + "x")).StatusCode);
        Assert.False((await Redeem(await CodeAsync(), secret: "invalid")).IsSuccessStatusCode);
        var before = await RefreshTokenAsync();
        var after = await RefreshTokenAsync();
        var competing = await RefreshTokenAsync();
        var expired = await CodeAsync();
        await Inspection.RunAsync<AuditFixture>(settings, async services =>
        {
            var users = services.Users;
            Assert.NotNull((await users.FindByNameAsync("reader"))!.GetProperty("LastLoginTime"));
            Assert.Null((await users.FindByNameAsync("admin"))!.GetProperty("LastLoginTime"));
            var logs = await services.Logs.GetListAsync();
            Assert.Contains(logs, x => x.Action == "BadPassword");
            Assert.Contains(logs, x => x.Action == "AccessDenied");
            Assert.Contains(logs, x => x.Action == "Success");
            var db = await services.Contexts
                .GetDbContextAsync();
            var file = await db.Applications.FindAsync("File");
            db.Entry(file!).CurrentValues.SetValues(new { Enabled = false });
        });
        var disabled = await client.GetAsync(path.Replace("iam", "file"));
        Assert.Null(disabled.Headers.Location);
        Assert.Equal(400, (int)disabled.StatusCode);
        Assert.Equal("应用不可用", await disabled.Content.ReadFromJsonAsync<string>());
        clock.Elapsed = TimeSpan.FromMinutes(1);
        Assert.Equal(400, (int)(await Redeem(expired)).StatusCode);
        clock.Elapsed = TimeSpan.FromMinutes(29);
        (await RefreshAsync(before)).EnsureSuccessStatusCode();
        clock.Elapsed = TimeSpan.FromMinutes(30);
        Assert.All(await Task.WhenAll(RefreshAsync(after), RefreshAsync(competing)),
            response => Assert.Equal(400, (int)response.StatusCode));
        Assert.StartsWith("/login?", (await client.GetAsync(path)).Headers.Location!.OriginalString);
        await Inspection.RunAsync<AuditFixture>(settings, async services =>
        {
            var logs = await services.Logs.GetListAsync();
            Assert.Single(logs, log => log.Action == "SessionExpired");
        });

        var logoutLogin = await Login("reader", password);
        client.DefaultRequestHeaders.Remove("Cookie");
        client.DefaultRequestHeaders.Add("Cookie", cookies.Split(';')[0] + "; " +
            logoutLogin.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        var pair = await (await Redeem(await CodeAsync())).Content.ReadFromJsonAsync<JsonElement>();
        using var logout = new HttpRequestMessage(HttpMethod.Post, "/auth/session?application=IAM")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["action"] = "logout" })
        };
        logout.Headers.Authorization = new("Bearer", pair.GetProperty("access_token").GetString());
        delayed.OnReceive = async () =>
        {
            using var probe = new HttpRequestMessage(HttpMethod.Get, "/auth/session?application=IAM");
            probe.Headers.Authorization = logout.Headers.Authorization;
            Assert.Equal(401, (int)(await client.SendAsync(probe)).StatusCode);
        };
        Assert.Equal(204, (int)(await client.SendAsync(logout)).StatusCode);
        var notification = Assert.Single(delayed.Messages);
        Assert.Equal("https://iam.example.org/bff/backchannel-logout", notification.Key);
        Assert.False(delayed.HasTraceContext);
        await receiver.WaitAsync(() => receiver.Spans.Any(s => s.Kind == 3 && s.Attributes.Any(a => a.Key == "http.response.status_code" && a.Value.Integer == 503)) &&
            receiver.Spans.Any(s => s.Kind == 2 && s.Attributes.Any(a => a.Key == "http.response.status_code" && a.Value.Integer == 204)), 30);
        var outbound = Assert.Single(receiver.Spans, s => s.Name == "http.logout");
        Assert.Equal(3, outbound.Kind);
        Assert.Equal(2, outbound.Status.Code);
        Assert.Equal(503, Assert.Single(outbound.Attributes, a => a.Key == "http.response.status_code").Value.Integer);
        var inbound = Assert.Single(receiver.Spans, s => s.SpanId == outbound.ParentSpanId);
        Assert.Equal(2, inbound.Kind);
        Assert.Equal(outbound.TraceId, inbound.TraceId);
        Assert.Equal(204, Assert.Single(inbound.Attributes, a => a.Key == "http.response.status_code").Value.Integer);
        Assert.NotEqual(2, inbound.Status?.Code);
        var token = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(notification.Value)["logout_token"].Single()!;
        Assert.NotEmpty(token);
        Assert.DoesNotContain(receiver.Payloads, bytes => bytes.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(token)) >= 0);
        Assert.Equal(400, (int)(await RefreshAsync(pair.GetProperty("refresh_token").GetString()!)).StatusCode);
        Assert.StartsWith("/login?", (await client.GetAsync(path)).Headers.Location!.OriginalString);
        await Inspection.RunAsync<AuditFixture>(settings, async services =>
        {
            var logs = await services.Logs.GetListAsync();
            Assert.Single(logs, log => log.Action == "Logout" && log.UserName == "reader" && log.ClientId == "IAM");
        });

        var secondLogin = await Login("reader", password);
        secondLogin.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Remove("Cookie");
        client.DefaultRequestHeaders.Add("Cookie", secondLogin.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        var current = await RefreshTokenAsync();
        var started = clock.Elapsed;
        for (var minute = 25; minute < 480; minute += 25)
        {
            clock.Elapsed = started + TimeSpan.FromMinutes(minute);
            var result = await RefreshAsync(current);
            result.EnsureSuccessStatusCode();
            var renewed = await result.Content.ReadFromJsonAsync<JsonElement>();
            current = renewed.GetProperty("refresh_token").GetString()!;
            using var activity = new HttpRequestMessage(HttpMethod.Get, "/auth/session?application=IAM");
            activity.Headers.Authorization = new("Bearer", renewed.GetProperty("access_token").GetString());
            activity.Headers.Add("X-Nexus-Activity", "1");
            (await client.SendAsync(activity)).EnsureSuccessStatusCode();
        }
        clock.Elapsed = started + TimeSpan.FromHours(8) - TimeSpan.FromSeconds(1);
        var beforeDeadline = await RefreshAsync(current);
        beforeDeadline.EnsureSuccessStatusCode();
        current = (await beforeDeadline.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("refresh_token").GetString()!;
        clock.Elapsed = started + TimeSpan.FromHours(8);
        Assert.Equal(400, (int)(await RefreshAsync(current)).StatusCode);
    }
}
