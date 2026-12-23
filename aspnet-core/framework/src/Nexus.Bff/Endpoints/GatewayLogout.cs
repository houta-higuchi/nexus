using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;

namespace Nexus.Bff.Endpoints;

internal sealed class GatewayLogout
{
    private readonly IOptionsMonitor<OpenIdConnectOptions> options;

    public GatewayLogout(IOptionsMonitor<OpenIdConnectOptions> options)
    {
        this.options = options;
    }

    public async Task<IResult> LogoutAsync(HttpContext ctx, string code)
    {
        if (await ctx.GetTokenAsync("access_token") is not { } token) return Results.Unauthorized();
        var oidc = options.Get("oidc");
        using var request = new HttpRequestMessage(HttpMethod.Post,
            new Uri(new Uri(oidc.Authority!), "auth/session?application=" + Uri.EscapeDataString(code)))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["action"] = "logout" })
        };
        request.Headers.Authorization = new("Bearer", token);
        using var response = await oidc.Backchannel.SendAsync(request, ctx.RequestAborted);
        if (response.StatusCode != System.Net.HttpStatusCode.NoContent)
            return Results.StatusCode(response.StatusCode == System.Net.HttpStatusCode.Unauthorized ? 401 : 503);
        return Results.SignOut(authenticationSchemes: ["session"]);
    }
}
