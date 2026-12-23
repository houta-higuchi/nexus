using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Nexus.Integration.TestBase.Fixtures;
using Nexus.TestBase.Timing;
using Nexus.Redis.Connections;
using StackExchange.Redis;
using Xunit;
using GatewayHost = Nexus.WebGateway.WebGateway;

namespace Nexus.Iam.IntegrationTests.Gateway;

public class TicketRenewalTests
{
    private readonly TestClock _clock = new TestClock();
    private readonly EphemeralDataProtectionProvider _keys = new EphemeralDataProtectionProvider();
    private readonly Guid _session = Guid.NewGuid();
    private readonly TaskCompletionSource _exchange = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _requests;

    public TicketRenewalTests()
    {
    }

    [Fact]
    public async Task Replicas_share_one_exchange_and_keep_other_clients_isolatedAsync()
    {
        await using var environment = new TestEnvironment();
        await environment.StartRedisAsync();
        var (first, database) = await StartAsync(environment, "IAM");
        var (second, _) = await StartAsync(environment, "IAM");
        var (file, _) = await StartAsync(environment, "File");
        var key = await first.StoreAsync(CreateTicket("old"));
        var other = await file.StoreAsync(CreateTicket("file", false));
        Assert.StartsWith("iam-web:ticket:", key);
        Assert.True(await database.SetContainsAsync($"iam-web:session:{_session:N}", key));
        Assert.True(await database.SetContainsAsync($"file-web:session:{_session:N}", other));
        Assert.Null(await file.RetrieveAsync(key));
        Assert.Null(await first.RetrieveAsync(other));

        var owner = first.RetrieveAsync(key);
        await _exchange.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var reader = second.RetrieveAsync(key);
        _release.SetResult();
        foreach (var result in await Task.WhenAll(owner, reader))
            Assert.Equal("renewed", result?.Properties.GetTokenValue("access_token"));
        Assert.Equal(1, _requests);
        Assert.False(await database.KeyExistsAsync(key + ":refresh"));
        Assert.InRange((await database.KeyTimeToLiveAsync(key)).GetValueOrDefault(), TimeSpan.FromMinutes(59), TimeSpan.FromHours(1));
        Assert.Equal("file", (await file.RetrieveAsync(other))?.Properties.GetTokenValue("access_token"));
    }

    [Theory]
    [InlineData("revoked")]
    [InlineData("replaced")]
    [InlineData("lease-lost")]
    [InlineData("expired")]
    public async Task Late_exchange_cannot_overwrite_new_stateAsync(string scenario)
    {
        await using var environment = new TestEnvironment();
        await environment.StartRedisAsync();
        var (store, database) = await StartAsync(environment, "IAM");
        var key = await store.StoreAsync(CreateTicket("old"));
        var renewal = store.RetrieveAsync(key);
        await _exchange.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var before = await database.StringGetAsync(key);
        switch (scenario)
        {
            case "revoked":
                await store.RemoveAsync(key);
                break;
            case "replaced":
                await store.RenewAsync(key, CreateTicket("replacement", false));
                break;
            case "lease-lost":
                await database.StringSetAsync(key + ":refresh", "successor", TimeSpan.FromSeconds(20));
                break;
            case "expired":
                _clock.Elapsed = TimeSpan.FromHours(1);
                break;
        }
        _release.SetResult();
        Assert.Null(await renewal);
        switch (scenario)
        {
            case "revoked":
                Assert.False(await database.KeyExistsAsync(key));
                break;
            case "replaced":
                Assert.Equal("replacement", (await store.RetrieveAsync(key))?.Properties.GetTokenValue("access_token"));
                break;
            case "lease-lost":
                Assert.Equal(before, await database.StringGetAsync(key));
                Assert.Equal("successor", (string?)await database.StringGetAsync(key + ":refresh"));
                break;
            case "expired":
                Assert.Null(await store.RetrieveAsync(key));
                Assert.Equal(1, _requests);
                break;
        }
    }

    private async Task<(ITicketStore Store, IDatabase Database)> StartAsync(TestEnvironment environment, string site)
    {
        var config = new ConfigurationBuilder().AddConfiguration(environment.Settings).AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Site"] = site, [site + ":Home"] = $"https://{site}.example.org/",
                [site + ":Secret"] = Guid.NewGuid().ToString("N"), ["Issuer"] = "https://auth.example.org/"
            }).Build();
        var gateway = await GatewayHost.CreateAsync(["--environment=Testing"], config, web =>
            web.UseTestServer().ConfigureServices(services =>
            {
                services.AddSingleton(_keys);
                services.AddSingleton<TimeProvider>(_clock);
                services.ConfigureAll<OpenIdConnectOptions>(options =>
                    options.BackchannelHttpHandler = new TokenEndpoint(this));
            }));
        await environment.StartHostAsync(gateway);
        var session = gateway.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get("session");
        var connection = await gateway.Services.GetRequiredService<RedisConnection>().GetAsync();
        return (session.SessionStore!, connection.GetDatabase());
    }

    private AuthenticationTicket CreateTicket(string token, bool refresh = true)
    {
        var now = _clock.GetUtcNow();
        var identity = new ClaimsIdentity([new Claim("sid", _session.ToString())], "session");
        var properties = new AuthenticationProperties { ExpiresUtc = now.AddHours(1) };
        properties.StoreTokens([
            new AuthenticationToken { Name = "access_token", Value = token },
            new AuthenticationToken { Name = "refresh_token", Value = "rotating" },
            new AuthenticationToken { Name = "expires_at", Value = now.AddMinutes(refresh ? 0 : 15).ToString("O") }
        ]);
        return new AuthenticationTicket(new ClaimsPrincipal(identity), properties, "session");
    }

    private sealed class TokenEndpoint : HttpMessageHandler
    {
        private readonly TicketRenewalTests _test;

        public TokenEndpoint(TicketRenewalTests test)
        {
            _test = test;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal("/connect/token", request.RequestUri!.AbsolutePath);
            Assert.Contains("refresh_token=rotating", await request.Content!.ReadAsStringAsync(ct));
            Interlocked.Increment(ref _test._requests);
            _test._exchange.TrySetResult();
            await _test._release.Task.WaitAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { access_token = "renewed", refresh_token = "next", expires_in = 900 })
            };
        }
    }
}
