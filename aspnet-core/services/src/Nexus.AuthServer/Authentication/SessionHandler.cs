using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Nexus.AuthServer.Logout;
using Nexus.Iam.Authentication;
using Nexus.Iam.Authorization;
using Nexus.Iam.Sessions;
using OpenIddict.Abstractions;
using Volo.Abp.Uow;
using static Nexus.AuthServer.Authentication.LoginEndpoints;

namespace Nexus.AuthServer.Authentication;

internal sealed class SessionHandler
{
    private readonly ILoginAppService service;
    private readonly ISessionLifecycleAppService sessions;
    private readonly IAdminAccess access;
    private readonly IUnitOfWorkManager units;
    private readonly BackchannelLogout logout;

    public SessionHandler(
        ILoginAppService service,
        ISessionLifecycleAppService sessions,
        IAdminAccess access,
        IUnitOfWorkManager units,
        BackchannelLogout logout)
    {
        this.service = service;
        this.sessions = sessions;
        this.access = access;
        this.units = units;
        this.logout = logout;
    }

    internal async Task<IResult> AppsAsync(HttpContext ctx, int? page)
    {
        if (page is < 1 or > int.MaxValue / 50) return Results.BadRequest();
        ctx.Response.Headers.CacheControl = "no-store";
        var session = (await ctx.AuthenticateAsync(Cookie)).Principal;
        if (session?.GetClaim("sub") is not { } subject ||
            !await sessions.ValidateAsync(SessionClaims.Read(session), false, ctx.RequestAborted) ||
            await service.FindAuthorizedAsync(subject, null, ctx.RequestAborted) is not { } user)
            return Results.Unauthorized();
        return Results.Ok(await access.ApplicationsAsync(user.Id, page ?? 1, ctx.RequestAborted));
    }

    internal async Task<IResult> LogoutAsync(HttpContext ctx, string application)
    {
        var principal = (await ctx.AuthenticateAsync(Scheme)).Principal;
        if (principal == null || principal.GetClaim("machine_client") != null || !principal.HasAudience(application)) return Results.Unauthorized();
        if (ctx.GetOpenIddictServerRequest()!.GetParameter("action")?.ToString() != "logout")
            return Results.BadRequest();
        using var unit = units.Begin(requiresNew: true, isTransactional: true);
        var sid = await sessions.LogoutAsync(SessionClaims.Read(principal), application, ctx.RequestAborted);
        var targets = sid == null ? null :
            await logout.TargetsAsync(principal.GetClaim("sub")!, sid.Value, ctx.RequestAborted);
        await unit.CompleteAsync(ctx.RequestAborted);
        if (sid == null) return Results.Unauthorized();
        await Task.WhenAll(targets!.Select(t => logout.SendAsync(t.Key, t.Value, sid.Value)));
        return Results.NoContent();
    }

    internal async Task<IResult> SessionAsync(HttpContext ctx, string application, bool? listApps, int? page, bool machine)
    {
        if (page is < 1 or > int.MaxValue / 50) return Results.BadRequest();
        var principal = (await ctx.AuthenticateAsync(Scheme)).Principal;
        if (principal?.GetClaim("sub") is not { } subject || !principal.HasAudience(application))
            return Results.Unauthorized();
        if (machine)
        {
            if (principal.GetClaim("machine_client") is not { } client || !principal.HasPresenter(client)
                || !subject.StartsWith("machine:", StringComparison.Ordinal)
                || !Guid.TryParseExact(subject.AsSpan(8), "D", out var machineId)) return Results.Unauthorized();
            ctx.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { machineId, clientId = client });
        }
        if (principal.GetClaim("machine_client") != null) return Results.Unauthorized();
        var enabled = await service.ClientEnabledAsync(principal.GetPresenters().SingleOrDefault(), application, ctx.RequestAborted);
        var user = await service.FindAuthorizedAsync(subject, application, ctx.RequestAborted, enabled);
        if (!await sessions.ValidateAsync(SessionClaims.Read(principal), user != null && ctx.Request.Headers["X-Nexus-Activity"] == "1",
                ctx.RequestAborted)) return Results.Unauthorized();
        return user == null ? Results.StatusCode(403) :
            Results.Ok(new
            {
                sub = subject, userName = user.UserName, realName = user.Name ?? user.UserName,
                permissions = await access.PermissionsAsync(user.Id, application, ctx.RequestAborted),
                applications = listApps == true ? await access.ApplicationsAsync(user.Id, page ?? 1, ctx.RequestAborted) : null
            });
    }
}
