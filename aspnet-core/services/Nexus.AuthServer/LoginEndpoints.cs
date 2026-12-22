using Volo.Abp.Identity;
using Volo.Abp.Uow;
using Microsoft.AspNetCore;
using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.WebUtilities;
using Nexus.Iam;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;

internal static class LoginEndpoints
{
    private const string Scheme = OpenIddictServerAspNetCoreDefaults.AuthenticationScheme;
    internal const string Cookie = "Nexus.Login";
    internal record Credentials(string UserName, string Password, string? ReturnUrl, string? NewPassword, string? Otp);

    internal static void Configure(IServiceCollection services)
    {
        services.AddSingleton<LoginLimits>();
        services.AddScoped<BackchannelLogout>();
        services.AddScoped<ILogoutNotifications>(sp => sp.GetRequiredService<BackchannelLogout>());
        services.AddHttpClient("logout", client => client.Timeout = TimeSpan.FromSeconds(4))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddAntiforgery(o => { o.HeaderName = "X-CSRF-TOKEN"; o.Cookie.SecurePolicy = CookieSecurePolicy.Always; });
        services.AddAuthentication().AddCookie(Cookie, o =>
        {
            o.Cookie.Name = "__Host-Nexus.Auth";
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            o.ExpireTimeSpan = TimeSpan.FromHours(8);
            o.SlidingExpiration = false;
        });
    }

    internal static void Map(WebApplication app)
    {
        app.MapGet("/auth/session", SessionAsync);
        app.MapPost("/auth/session", LogoutAsync);
        app.MapGet("/auth/apps", async (HttpContext ctx, SessionService sessions, LoginService login, AdminAccess access, int? page) =>
        {
            if (page is < 1 or > int.MaxValue / 50) return Results.BadRequest();
            ctx.Response.Headers.CacheControl = "no-store";
            var session = (await ctx.AuthenticateAsync(Cookie)).Principal;
            if (session?.GetClaim("sub") is not { } subject ||
                !await sessions.ValidateAsync(session, false, ctx.RequestAborted) ||
                await login.FindAuthorizedAsync(subject, null, ctx.RequestAborted) is not { } user)
                return Results.Unauthorized();
            return Results.Ok(await access.ApplicationsAsync(user.Id, page ?? 1, ctx.RequestAborted));
        });
        app.MapGet("/auth/context", ContextAsync);
        app.MapPost("/auth/login", LoginAsync);
        app.MapPost("/connect/token", ExchangeAsync);
        app.MapGet("/connect/authorize", AuthorizeAsync);
    }

    private static async Task<BusinessApplication?> ResolveAsync(string url, LoginService service, CancellationToken ct)
    {
        const string prefix = "/connect/authorize?";
        if (!url.StartsWith(prefix, StringComparison.Ordinal) || url.Contains('#') || url.Any(char.IsControl)) return null;
        var query = QueryHelpers.ParseQuery(url[(prefix.Length - 1)..]);
        return await service.ResolveAsync(query.GetValueOrDefault("client_id").ToString(),
            query.GetValueOrDefault("redirect_uri").ToString(), ct);
    }

    private static async Task<IResult> LogoutAsync(HttpContext ctx, string application,
        SessionService sessions, IUnitOfWorkManager units, BackchannelLogout logout)
    {
        var principal = (await ctx.AuthenticateAsync(Scheme)).Principal;
        if (principal == null || !principal.HasAudience(application)) return Results.Unauthorized();
        if (ctx.GetOpenIddictServerRequest()!.GetParameter("action")?.ToString() != "logout")
            return Results.BadRequest();
        using var unit = units.Begin(requiresNew: true, isTransactional: true);
        var sid = await sessions.LogoutAsync(principal, application, ctx.RequestAborted);
        var targets = sid == null ? null :
            await logout.TargetsAsync(principal.GetClaim("sub")!, sid.Value, ctx.RequestAborted);
        await unit.CompleteAsync(ctx.RequestAborted);
        if (sid == null) return Results.Unauthorized();
        await Task.WhenAll(targets!.Select(t => logout.SendAsync(t.Key, t.Value, sid.Value)));
        return Results.NoContent();
    }

    private static async Task<IResult> SessionAsync(HttpContext ctx, LoginService service, SessionService sessions, string application,
        AdminAccess access, bool? listApps, int? page)
    {
        if (page is < 1 or > int.MaxValue / 50) return Results.BadRequest();
        var principal = (await ctx.AuthenticateAsync(Scheme)).Principal;
        if (principal?.GetClaim("sub") is not { } subject || !principal.HasAudience(application))
            return Results.Unauthorized();
        var enabled = await service.ClientEnabledAsync(principal.GetPresenters().SingleOrDefault(), application, ctx.RequestAborted);
        var user = await service.FindAuthorizedAsync(subject, application, ctx.RequestAborted, enabled);
        if (!await sessions.ValidateAsync(principal, user != null && ctx.Request.Headers["X-Nexus-Activity"] == "1",
                ctx.RequestAborted)) return Results.Unauthorized();
        return user == null ? Results.StatusCode(403) :
            Results.Ok(new
            {
                sub = subject, userName = user.UserName, realName = user.Name ?? user.UserName,
                permissions = await service.GetPermissionsAsync(user, application, ctx.RequestAborted),
                applications = listApps == true ? await access.ApplicationsAsync(user.Id, page ?? 1, ctx.RequestAborted) : null
            });
    }

    private static async Task<IResult> ContextAsync(string? returnUrl, HttpContext ctx,
        LoginService service, IAntiforgery csrf)
    {
        var target = returnUrl == null ? null : await ResolveAsync(returnUrl, service, ctx.RequestAborted);
        if (returnUrl != null && target == null) return Results.BadRequest();
        if (target is { Enabled: false }) return Results.BadRequest("应用不可用");
        return Results.Ok(new
        {
            icon = target?.Icon ?? "/icons/" + Uri.EscapeDataString(target?.Code ?? "IAM") + ".svg",
            name = target?.Name ?? "Nexus",
            csrfToken = csrf.GetAndStoreTokens(ctx).RequestToken
        });
    }

    private static string Device(string agent)
    {
        var browser = SecurityHistory.BrowserName(agent) ?? "浏览器";
        var platform = agent.Contains("Android") ? "Android" : agent.Contains("iPhone") ? "iPhone"
            : agent.Contains("iPad") ? "iPad" : agent.Contains("Windows") ? "Windows"
            : agent.Contains("Macintosh") ? "macOS" : agent.Contains("Linux") ? "Linux" : "未知设备";
        return $"{platform} · {browser}";
    }

    private static async Task<IResult> LoginAsync(Credentials input, HttpContext ctx, SessionService sessions,
        LoginService service, IAntiforgery csrf, LoginLimits limits, IdentitySecurityLogManager audit)
    {
        if (!await csrf.IsRequestValidAsync(ctx) || input.UserName is not { Length: > 0 and <= 256 } ||
            input.Password is not { Length: > 0 and <= 128 }) return Results.BadRequest();
        using var unit = ctx.RequestServices.GetRequiredService<IUnitOfWorkManager>().Begin(isTransactional: true);
        var target = input.ReturnUrl == null ? null : await ResolveAsync(input.ReturnUrl, service, ctx.RequestAborted);
        if (input.ReturnUrl != null && target == null) return Results.BadRequest();
        if (target is { Enabled: false }) return Results.BadRequest("应用不可用");
        ctx.Response.Headers.CacheControl = "no-store";
        if (limits.Check(ctx.Connection.RemoteIpAddress?.ToString(), input.UserName) is { } reason)
        {
            await audit.SaveAsync(new IdentitySecurityLogContext
                { Identity = "Nexus", Action = reason, UserName = input.UserName, ClientId = target?.Code });
            await unit.CompleteAsync(ctx.RequestAborted);
            return Results.Unauthorized();
        }
        var (user, status, challenge, recoveryCode) = await service.LoginAsync(input.UserName, input.Password, target?.Code,
            input.NewPassword, input.Otp, ctx.RequestAborted);
        var sid = status == LoginOutcome.Success ? await sessions.CreateAsync(user!.Id, Device(ctx.Request.Headers.UserAgent.ToString())) : Guid.Empty;
        await unit.CompleteAsync(ctx.RequestAborted);
        if (challenge != null) return Results.Conflict(challenge);
        if (status == LoginOutcome.AccessDenied) return Results.StatusCode(403);
        if (status != LoginOutcome.Success) return Results.Unauthorized();
        var identity = new ClaimsIdentity(Cookie);
        identity.AddClaim(new Claim("sub", user!.Id.ToString()));
        identity.AddClaim(new Claim("sid", sid.ToString()));
        await ctx.SignInAsync(Cookie, new ClaimsPrincipal(identity));
        return Results.Ok(new { redirectUri = input.ReturnUrl ?? "/", recoveryCode });
    }

    private static async Task<IResult> AuthorizeAsync(HttpContext ctx, LoginService service, SessionService sessions,
        BackchannelLogout logout)
    {
        var request = ctx.GetOpenIddictServerRequest()!;
        var target = await service.ResolveAsync(request.ClientId!, request.RedirectUri!, ctx.RequestAborted);
        if (target == null) return Results.BadRequest("Invalid target");
        if (request.CodeChallengeMethod != "S256") return Results.BadRequest("S256 required");
        if (!target.Enabled) return Results.BadRequest("应用不可用");
        var session = (await ctx.AuthenticateAsync(Cookie)).Principal;
        if (session == null || !await sessions.ValidateAsync(session, false, ctx.RequestAborted))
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

    private static async Task<IResult> ExchangeAsync(HttpContext ctx, LoginService service, SessionService sessions, TimeProvider time)
    {
        var principal = (await ctx.AuthenticateAsync(Scheme)).Principal;
        if (principal?.GetExpirationDate() is not { } expiry || expiry <= time.GetUtcNow()
            || !await sessions.ValidateAsync(principal, false, ctx.RequestAborted)
            || principal.GetResources().SingleOrDefault() is not { } code
            || !await service.ClientEnabledAsync(ctx.GetOpenIddictServerRequest()!.ClientId, code, ctx.RequestAborted)
            || await service.FindAuthorizedAsync(principal.GetClaim("sub")!, code, ctx.RequestAborted) == null)
            return Results.Forbid(authenticationSchemes: [Scheme]);
        return Results.SignIn(principal, authenticationScheme: Scheme);
    }
}
