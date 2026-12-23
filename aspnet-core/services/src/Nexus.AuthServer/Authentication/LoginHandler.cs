using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.WebUtilities;
using Nexus.Core.Browsers;
using Nexus.Iam.Authentication;
using Volo.Abp.Identity;
using Volo.Abp.Uow;
using static Nexus.AuthServer.Authentication.LoginEndpoints;

namespace Nexus.AuthServer.Authentication;

internal sealed class LoginHandler
{
    private readonly ILoginAppService service;
    private readonly IAntiforgery csrf;
    private readonly LoginLimits limits;
    private readonly IdentitySecurityLogManager audit;
    private readonly IUnitOfWorkManager units;

    public LoginHandler(
        ILoginAppService service,
        IAntiforgery csrf,
        LoginLimits limits,
        IdentitySecurityLogManager audit,
        IUnitOfWorkManager units)
    {
        this.service = service;
        this.csrf = csrf;
        this.limits = limits;
        this.audit = audit;
        this.units = units;
    }

    internal async Task<LoginApplicationDto?> ResolveAsync(string url, CancellationToken ct)
    {
        const string prefix = "/connect/authorize?";
        if (!url.StartsWith(prefix, StringComparison.Ordinal) || url.Contains('#') || url.Any(char.IsControl)) return null;
        var query = QueryHelpers.ParseQuery(url[(prefix.Length - 1)..]);
        return await service.ResolveAsync(query.GetValueOrDefault("client_id").ToString(),
            query.GetValueOrDefault("redirect_uri").ToString(), ct);
    }

    internal async Task<IResult> ContextAsync(string? returnUrl, HttpContext ctx)
    {
        var target = returnUrl == null ? null : await ResolveAsync(returnUrl, ctx.RequestAborted);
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
        var browser = BrowserInfo.BrowserName(agent) ?? "浏览器";
        var platform = agent.Contains("Android") ? "Android" : agent.Contains("iPhone") ? "iPhone"
            : agent.Contains("iPad") ? "iPad" : agent.Contains("Windows") ? "Windows"
            : agent.Contains("Macintosh") ? "macOS" : agent.Contains("Linux") ? "Linux" : "未知设备";
        return $"{platform} · {browser}";
    }

    internal async Task<IResult> LoginAsync(Credentials input, HttpContext ctx)
    {
        if (!await csrf.IsRequestValidAsync(ctx) || input.UserName is not { Length: > 0 and <= 256 } ||
            input.Password is not { Length: > 0 and <= PasswordLimits.MaxLength }) return Results.BadRequest();
        using var unit = units.Begin(isTransactional: true);
        var target = input.ReturnUrl == null ? null : await ResolveAsync(input.ReturnUrl, ctx.RequestAborted);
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
        var result = await service.LoginAsync(new LoginInput(input.UserName, input.Password, target?.Code,
            input.NewPassword, Device(ctx.Request.Headers.UserAgent.ToString())), ctx.RequestAborted);
        await unit.CompleteAsync(ctx.RequestAborted);
        if (result.Challenge != null) return Results.Conflict(result.Challenge);
        if (result.Outcome == LoginOutcome.AccessDenied) return Results.StatusCode(403);
        if (result.Outcome != LoginOutcome.Success) return Results.Unauthorized();
        var identity = new ClaimsIdentity(Cookie);
        identity.AddClaim(new Claim("sub", result.UserId!.Value.ToString()));
        identity.AddClaim(new Claim("sid", result.SessionId!.Value.ToString()));
        await ctx.SignInAsync(Cookie, new ClaimsPrincipal(identity));
        return Results.Ok(new { redirectUri = input.ReturnUrl ?? "/" });
    }
}
