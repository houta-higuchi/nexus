using System.Text.Json;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Nexus.Bff.Authentication;
using Nexus.Redis.Connections;

namespace Nexus.Bff.Endpoints;

public sealed class BackchannelEndpoint
{
    private readonly IOptionsMonitor<OpenIdConnectOptions> options;
    private readonly RedisConnection redis;

    public BackchannelEndpoint(IOptionsMonitor<OpenIdConnectOptions> options, RedisConnection redis)
    {
        this.options = options;
        this.redis = redis;
    }

    public const string Path = "/bff/backchannel-logout";
    private const string Event = "http://schemas.openid.net/event/backchannel-logout";

    internal async Task<IResult> ReceiveAsync(HttpContext ctx)
    {
        if (!ctx.Request.HasFormContentType) return Results.BadRequest();
        var form = await ctx.Request.ReadFormAsync(ctx.RequestAborted);
        var token = form["logout_token"].ToString();
        var handler = new JsonWebTokenHandler();
        if (!handler.CanReadToken(token)) return Results.BadRequest();
        var oidc = options.Get("oidc");
        var metadata = await oidc.ConfigurationManager!.GetConfigurationAsync(ctx.RequestAborted);
        var result = await handler.ValidateTokenAsync(token, new TokenValidationParameters
        {
            IssuerSigningKeys = metadata.SigningKeys, ValidIssuer = oidc.Authority,
            ValidAudience = oidc.ClientId, ValidTypes = ["logout+jwt"], ClockSkew = TimeSpan.FromSeconds(10)
        });
        if (!result.IsValid || result.SecurityToken is not JsonWebToken jwt ||
            string.IsNullOrEmpty(jwt.Id) || jwt.IssuedAt == DateTime.MinValue ||
            jwt.IssuedAt > DateTime.UtcNow.AddSeconds(10) || jwt.TryGetClaim("nonce", out _) ||
            !jwt.TryGetPayloadValue<string>("sid", out var value) || !Guid.TryParse(value, out var sid) ||
            !jwt.TryGetPayloadValue<JsonElement>("events", out var events) ||
            events.ValueKind != JsonValueKind.Object || !events.TryGetProperty(Event, out var item) ||
            item.ValueKind != JsonValueKind.Object) return Results.BadRequest();

        var connection = await redis.GetAsync(ctx.RequestAborted);
        await TicketCache.RemoveSessionAsync(connection.GetDatabase(), oidc.ClientId!, sid);
        return Results.Ok();
    }
}
