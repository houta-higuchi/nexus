using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Server;

namespace Nexus.AuthServer.Logout;

internal sealed class BackchannelLogout
{
    private readonly IOpenIddictApplicationManager clients;
    private readonly IOpenIddictAuthorizationManager grants;
    private readonly IOptionsMonitor<OpenIddictServerOptions> options;
    private readonly IHttpClientFactory http;
    private readonly ILogger<BackchannelLogout> log;
    private readonly Volo.Abp.Uow.IUnitOfWorkManager units;

    public BackchannelLogout(
        IOpenIddictApplicationManager clients,
        IOpenIddictAuthorizationManager grants,
        IOptionsMonitor<OpenIddictServerOptions> options,
        IHttpClientFactory http,
        ILogger<BackchannelLogout> log,
        Volo.Abp.Uow.IUnitOfWorkManager units)
    {
        this.clients = clients;
        this.grants = grants;
        this.options = options;
        this.http = http;
        this.log = log;
        this.units = units;
    }

    private const string Event = "http://schemas.openid.net/event/backchannel-logout";

    // Keep the browser association on the ad-hoc authorization OpenIddict would otherwise create.
    public async Task AssociateAsync(ClaimsPrincipal principal, string clientId, CancellationToken ct)
    {
        var client = await clients.FindByClientIdAsync(clientId, ct);
        var descriptor = new OpenIddictAuthorizationDescriptor
        {
            ApplicationId = await clients.GetIdAsync(client!, ct),
            Subject = principal.GetClaim("sub"),
            Status = OpenIddictConstants.Statuses.Valid,
            Type = OpenIddictConstants.AuthorizationTypes.AdHoc,
            Properties = { ["sid"] = JsonSerializer.SerializeToElement(principal.GetClaim("sid")) }
        };
        descriptor.Scopes.UnionWith(principal.GetScopes());
        var grant = await grants.CreateAsync(descriptor, ct);
        principal.SetAuthorizationId(await grants.GetIdAsync(grant, ct));
    }

    public async Task<Dictionary<string, Uri>> TargetsAsync(string subject, Guid sid, CancellationToken ct)
    {
        var targets = new Dictionary<string, Uri>();
        await foreach (var grant in grants.FindBySubjectAsync(subject, ct))
        {
            var props = await grants.GetPropertiesAsync(grant, ct);
            if (!props.TryGetValue("sid", out var value) || value.GetString() != sid.ToString()) continue;
            var id = await grants.GetApplicationIdAsync(grant, ct);
            if (id == null || await clients.FindByIdAsync(id, ct) is not { } client ||
                await clients.GetClientIdAsync(client, ct) is not { } audience) continue;
            foreach (var url in await clients.GetRedirectUrisAsync(client, ct))
            {
                if (Uri.TryCreate(url, UriKind.Absolute, out var callback) &&
                    callback.Scheme == "https" && callback.AbsolutePath == "/bff/callback")
                    targets[audience] = new Uri(callback, "/bff/backchannel-logout");
            }
        }
        return targets;
    }

    public async Task SendAsync(string audience, Uri endpoint, Guid sid)
    {
        try
        {
            var server = options.CurrentValue;
            var now = DateTime.UtcNow;
            var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                SigningCredentials = server.SigningCredentials.First(c => c.Key is AsymmetricSecurityKey),
                TokenType = "logout+jwt", Issuer = server.Issuer!.AbsoluteUri, Audience = audience,
                IssuedAt = now, Expires = now.AddMinutes(2),
                Claims = new Dictionary<string, object>
                {
                    ["sid"] = sid.ToString(), ["jti"] = Guid.NewGuid().ToString("N"),
                    ["events"] = new Dictionary<string, object> { [Event] = new Dictionary<string, object>() }
                }
            });
            using var client = http.CreateClient("logout");
            using var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["logout_token"] = token });
            using var result = await client.PostAsync(endpoint, form);
            result.EnsureSuccessStatusCode();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            log.LogWarning("Logout notification failed for {ClientId}", audience);
        }
    }

    public async Task NotifyAsync(Guid owner, Guid id, CancellationToken ct)
    {
        var targets = await TargetsAsync(owner.ToString(), id, ct);
        units.Current!.OnCompleted(() => Task.WhenAll(targets.Select(t => SendAsync(t.Key, t.Value, id))));
    }
}
