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
    private const string Cookie = "Nexus.Login";
    internal record Credentials(string UserName, string Password, string? ReturnUrl);

    internal static void Configure(IServiceCollection services)
    {
        services.AddAntiforgery(o => { o.HeaderName = "X-CSRF-TOKEN"; o.Cookie.SecurePolicy = CookieSecurePolicy.Always; });
        services.AddAuthentication().AddCookie(Cookie, o =>
        {
            o.Cookie.Name = "__Host-Nexus.Auth";
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            o.ExpireTimeSpan = TimeSpan.FromMinutes(30);
            o.SlidingExpiration = false;
        });
    }

    internal static void Map(WebApplication app)
    {
        app.MapGet("/auth/session", SessionAsync);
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

    private static async Task<IResult> SessionAsync(HttpContext ctx, LoginService service, string application)
    {
        var principal = (await ctx.AuthenticateAsync(Scheme)).Principal;
        if (principal?.GetClaim("sub") is not { } subject || !principal.HasAudience(application))
            return Results.Unauthorized();
        var user = await service.FindAuthorizedAsync(subject, application);
        return user == null ? Results.StatusCode(403) :
            Results.Ok(new
            {
                sub = subject, userName = user.UserName, realName = user.Name ?? user.UserName,
                permissions = await service.GetPermissionsAsync(user, application)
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
            icon = "/icons/" + Uri.EscapeDataString(target?.Code ?? "IAM") + ".svg",
            name = target?.Name ?? "Nexus",
            csrfToken = csrf.GetAndStoreTokens(ctx).RequestToken
        });
    }

    private static async Task<IResult> LoginAsync(Credentials input, HttpContext ctx,
        LoginService service, IAntiforgery csrf)
    {
        if (!await csrf.IsRequestValidAsync(ctx) || input.UserName is not { Length: > 0 and <= 256 } ||
            input.Password is not { Length: > 0 and <= 128 }) return Results.BadRequest();
        using var unit = ctx.RequestServices.GetRequiredService<IUnitOfWorkManager>().Begin(isTransactional: true);
        var target = input.ReturnUrl == null ? null : await ResolveAsync(input.ReturnUrl, service, ctx.RequestAborted);
        if (input.ReturnUrl != null && target == null) return Results.BadRequest();
        if (target is { Enabled: false }) return Results.BadRequest("应用不可用");
        var (user, status) = await service.LoginAsync(input.UserName, input.Password, target?.Code);
        await unit.CompleteAsync(ctx.RequestAborted);
        if (status != 200) return Results.StatusCode(status);
        var identity = new ClaimsIdentity(Cookie);
        identity.AddClaim(new Claim("sub", user!.Id.ToString()));
        identity.AddClaim(new Claim("sid", Guid.NewGuid().ToString()));
        await ctx.SignInAsync(Cookie, new ClaimsPrincipal(identity));
        return Results.Ok(new { redirectUri = input.ReturnUrl ?? "/" });
    }

    private static async Task<IResult> AuthorizeAsync(HttpContext ctx, LoginService service)
    {
        var request = ctx.GetOpenIddictServerRequest()!;
        var target = await service.ResolveAsync(request.ClientId!, request.RedirectUri!, ctx.RequestAborted);
        if (target == null) return Results.BadRequest("Invalid target");
        if (request.CodeChallengeMethod != "S256") return Results.BadRequest("S256 required");
        if (!target.Enabled) return Results.BadRequest("应用不可用");
        var session = (await ctx.AuthenticateAsync(Cookie)).Principal;
        if (session == null) return Results.Redirect("/login?returnUrl=" +
            Uri.EscapeDataString(ctx.Request.Path + ctx.Request.QueryString));
        var user = await service.FindAuthorizedAsync(session.GetClaim("sub")!, target.Code);
        if (user == null)
            return Results.Content("""
                <!doctype html><html lang="zh-CN"><meta charset="utf-8">
                <title>403 无权访问</title><main><h1>403 无权访问此应用</h1>
                <a href="/">返回门户</a></main></html>
                """, "text/html; charset=utf-8", statusCode: 403);
        session.SetClaim("name", user.UserName).SetScopes(request.GetScopes()).SetResources(target.Code);
        session.SetDestinations(c => c.Type is "sub" or "name" or "sid" ? ["access_token", "id_token"] : []);
        return Results.SignIn(session, authenticationScheme: Scheme);
    }

    private static async Task<IResult> ExchangeAsync(HttpContext ctx, LoginService service, TimeProvider time)
    {
        var principal = (await ctx.AuthenticateAsync(Scheme)).Principal;
        if (principal?.GetExpirationDate() is not { } expiry || expiry <= time.GetUtcNow()
            || principal.GetResources().SingleOrDefault() is not { } code
            || await service.FindAuthorizedAsync(principal.GetClaim("sub")!, code) == null)
            return Results.Forbid(authenticationSchemes: [Scheme]);
        return Results.SignIn(principal, authenticationScheme: Scheme);
    }
}
