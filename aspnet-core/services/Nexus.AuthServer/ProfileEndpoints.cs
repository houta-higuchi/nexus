using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Nexus.Iam;
using Npgsql;
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;

internal static class ProfileEndpoints
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal record Edit(string? Name, string? Email, string? PhoneNumber);

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal record ChangePassword(string? Password, string? NewPassword);

    internal static void Map(WebApplication app)
    {
        var group = app.MapGroup("/auth/profile").AddEndpointFilter(AuthenticateAsync);
        group.MapGet("", (HttpContext ctx, IAntiforgery csrf) =>
        {
            var user = Owner(ctx);
            return Results.Ok(new
            {
                user.UserName, user.Name, email = UserProfile.EmailOrNull(user.Id, user.Email),
                user.PhoneNumber, csrfToken = csrf.GetAndStoreTokens(ctx).RequestToken
            });
        });
        group.MapGet("/devices", async (HttpContext ctx, SessionService sessions, int? page) =>
            page is < 1 or > int.MaxValue / 20 ? Results.BadRequest() :
                Results.Ok(await sessions.OnlineAsync(Owner(ctx).Id, Guid.Parse(ctx.User.FindFirst("sid")!.Value),
                    page ?? 1, ctx.RequestAborted)));
        group.MapPost("/devices/{id:guid}/logout", EndDeviceAsync);
        group.MapGet("/logins", async (HttpContext ctx, SecurityHistory history) =>
            Results.Ok(await history.RecentAsync(Owner(ctx).Id, ctx.RequestAborted)));
        group.MapPost("", SaveAsync);
        group.MapPost("/password", ChangePasswordAsync);
    }

    private static async Task<IResult> EndDeviceAsync(HttpContext ctx, Guid id, SessionService sessions,
        BackchannelLogout logout, IUnitOfWorkManager units, IdentitySecurityLogManager audit)
    {
        var user = Owner(ctx);
        var current = Guid.Parse(ctx.User.FindFirst("sid")!.Value);
        if (await sessions.RevokeAsync(user.Id, id, current, ctx.RequestAborted) == 0) return Results.NotFound();
        await audit.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = "Nexus", Action = "DeviceLogout", UserName = user.UserName, ClientId = "SSO"
        });
        var targets = await logout.TargetsAsync(user.Id.ToString(), id, ctx.RequestAborted);
        units.Current!.OnCompleted(() => Task.WhenAll(targets.Select(t => logout.SendAsync(t.Key, t.Value, id))));
        return Results.NoContent();
    }

    private static IdentityUser Owner(HttpContext ctx) => (IdentityUser)ctx.Items[typeof(IdentityUser)]!;

    private static async ValueTask<object?> AuthenticateAsync(EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var ctx = context.HttpContext;
        var services = ctx.RequestServices;
        var ct = ctx.RequestAborted;
        ctx.Response.Headers.CacheControl = "no-store";
        var session = (await ctx.AuthenticateAsync(LoginEndpoints.Cookie)).Principal;
        if (session == null) return Results.Unauthorized();
        ctx.User = session;
        var write = !HttpMethods.IsGet(ctx.Request.Method);
        if (write && !await services.GetRequiredService<IAntiforgery>().IsRequestValidAsync(ctx))
            return Results.BadRequest();
        using var unit = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        if (!await services.GetRequiredService<SessionService>().ValidateAsync(session, write, ct))
        {
            await unit.CompleteAsync(ct);
            return Results.Unauthorized();
        }
        var user = await services.GetRequiredService<LoginService>().FindAuthorizedAsync(session.FindFirst("sub")!.Value, null);
        if (user == null || user.IsDeleted) return Results.Unauthorized();
        ctx.Items[typeof(IdentityUser)] = user;
        using var actor = services.GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(
            new ClaimsIdentity([.. session.Claims, new Claim(AbpClaimTypes.UserId, user.Id.ToString()),
                new Claim(AbpClaimTypes.UserName, user.UserName)], LoginEndpoints.Cookie)));
        try
        {
            var result = await next(context);
            if (result is not IStatusCodeHttpResult { StatusCode: >= 400 }) await unit.CompleteAsync(ct);
            return result;
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Results.Conflict();
        }
        catch (Volo.Abp.Data.AbpDbConcurrencyException)
        {
            return Results.StatusCode(412);
        }
    }

    private static async Task<IResult> ChangePasswordAsync(HttpContext ctx, ChangePassword input,
        UserAdministration users)
    {
        var sid = Guid.Parse(ctx.User.FindFirst("sid")!.Value);
        return await users.ChangeOwnPasswordAsync(Owner(ctx), sid, input.Password, input.NewPassword, ctx.RequestAborted)
            ? Results.NoContent() : Results.BadRequest();
    }

    private static async Task<IResult> SaveAsync(HttpContext ctx, Edit input, UserAdministration users)
    {
        var user = Owner(ctx);
        var profile = new UserProfile(user.UserName, input.Name, input.Email, input.PhoneNumber);
        return await users.SaveAsync(user.Id, profile, null, ctx.RequestAborted, self: true) switch
        {
            UserResult.Saved => Results.Ok(),
            UserResult.Duplicate => Results.Conflict(),
            _ => Results.BadRequest()
        };
    }
}
