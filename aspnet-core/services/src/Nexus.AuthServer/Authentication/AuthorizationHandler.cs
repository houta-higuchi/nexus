using System.Security.Claims;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Nexus.AuthServer.Logout;
using Nexus.Iam.Authentication;
using Nexus.Iam.Sessions;
using OpenIddict.Abstractions;
using static Nexus.AuthServer.Authentication.LoginEndpoints;

namespace Nexus.AuthServer.Authentication;

internal sealed class AuthorizationHandler
{
    private readonly ILoginAppService service;
    private readonly ISessionLifecycleAppService sessions;
    private readonly BackchannelLogout logout;
    private readonly TimeProvider time;

    public AuthorizationHandler(
        ILoginAppService service,
        ISessionLifecycleAppService sessions,
        BackchannelLogout logout,
        TimeProvider time)
    {
        this.service = service;
        this.sessions = sessions;
        this.logout = logout;
        this.time = time;
    }

    internal async Task<IResult> AuthorizeAsync(HttpContext ctx)
    {
        var request = ctx.GetOpenIddictServerRequest()!;
        var target = await service.ResolveAsync(request.ClientId!, request.RedirectUri!, ctx.RequestAborted);
        if (target == null) return Results.BadRequest("Invalid target");
        if (request.CodeChallengeMethod != "S256") return Results.BadRequest("S256 required");
        if (!target.Enabled) return Results.BadRequest("应用不可用");
        var session = (await ctx.AuthenticateAsync(Cookie)).Principal;
        if (session == null || !await sessions.ValidateAsync(SessionClaims.Read(session), false, ctx.RequestAborted))
            return Results.Redirect("/login?returnUrl=" +
            Uri.EscapeDataString(ctx.Request.Path + ctx.Request.QueryString));
        var user = await service.FindAuthorizedAsync(session.GetClaim("sub")!, target.Code, ctx.RequestAborted);
        if (user == null)
            return Results.Content("""
                <!doctype html><html lang="zh-CN"><meta charset="utf-8">
                <title>403 无权访问</title><main><h1>403 无权访问此应用</h1>
                <a href="/">返回门户</a></main></html>
                """, "text/html; charset=utf-8", statusCode: 403);
        session.SetClaim("name", user.UserName).SetScopes(request.GetScopes()).SetResources(target.Code);
        await logout.AssociateAsync(session, request.ClientId!, ctx.RequestAborted);
        session.SetDestinations(c => c.Type is "sub" or "name" or "sid" ? ["access_token", "id_token"] : []);
        return Results.SignIn(session, authenticationScheme: Scheme);
    }

    internal async Task<IResult> ExchangeAsync(HttpContext ctx)
    {
        var request = ctx.GetOpenIddictServerRequest()!;
        if (request.IsClientCredentialsGrantType())
        {
            if (request.ClientId is not { } client || (string?)request.GetParameter("target_application") is not { Length: > 0 and <= 64 } audience
                || request.Scope != null || request.GetAudiences().Length != 0 || request.GetResources().Length != 0
                || await service.MachineAsync(client, audience, ctx.RequestAborted) is not { } id)
                return Results.Forbid(authenticationSchemes: [Scheme]);
            var machine = new ClaimsPrincipal(new ClaimsIdentity(Scheme));
            machine.SetClaim("sub", $"machine:{id:D}").SetClaim("machine_client", client)
                .SetResources(audience).SetPresenters(client);
            machine.SetDestinations(c => c.Type is "sub" or "machine_client" ? ["access_token"] : []);
            return Results.SignIn(machine, authenticationScheme: Scheme);
        }

        var principal = (await ctx.AuthenticateAsync(Scheme)).Principal;
        if (principal?.GetExpirationDate() is not { } expiry || expiry <= time.GetUtcNow()
            || !await sessions.ValidateAsync(SessionClaims.Read(principal), false, ctx.RequestAborted)
            || principal.GetResources().SingleOrDefault() is not { } code
            || !await service.ClientEnabledAsync(ctx.GetOpenIddictServerRequest()!.ClientId, code, ctx.RequestAborted)
            || await service.FindAuthorizedAsync(principal.GetClaim("sub")!, code, ctx.RequestAborted) == null)
            return Results.Forbid(authenticationSchemes: [Scheme]);
        return Results.SignIn(principal, authenticationScheme: Scheme);
    }
}
