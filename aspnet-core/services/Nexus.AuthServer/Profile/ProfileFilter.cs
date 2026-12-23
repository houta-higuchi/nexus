using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Nexus.AuthServer.Authentication;
using Nexus.Iam.Authentication;
using Nexus.Iam.Errors;
using Nexus.Iam.Sessions;
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;

namespace Nexus.AuthServer.Profile;

internal sealed class ProfileFilter : IEndpointFilter
{
    private readonly IAntiforgery csrf;
    private readonly IUnitOfWorkManager units;
    private readonly ISessionLifecycleAppService sessions;
    private readonly ILoginAppService login;
    private readonly ICurrentPrincipalAccessor principals;

    public ProfileFilter(
        IAntiforgery csrf,
        IUnitOfWorkManager units,
        ISessionLifecycleAppService sessions,
        ILoginAppService login,
        ICurrentPrincipalAccessor principals)
    {
        this.csrf = csrf;
        this.units = units;
        this.sessions = sessions;
        this.login = login;
        this.principals = principals;
    }

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var ctx = context.HttpContext;
        var ct = ctx.RequestAborted;
        ctx.Response.Headers.CacheControl = "no-store";
        var session = (await ctx.AuthenticateAsync(LoginEndpoints.Cookie)).Principal;
        if (session == null) return Results.Unauthorized();
        ctx.User = session;
        var write = !HttpMethods.IsGet(ctx.Request.Method);
        if (write && !await csrf.IsRequestValidAsync(ctx))
            return Results.BadRequest();
        using var unit = units.Begin(requiresNew: true, isTransactional: true);
        if (!await sessions.ValidateAsync(SessionClaims.Read(session), write, ct))
        {
            await unit.CompleteAsync(ct);
            return Results.Unauthorized();
        }
        var user = await login.FindAuthorizedAsync(session.FindFirst("sub")!.Value, null, ct);
        if (user == null) return Results.Unauthorized();
        ctx.Items[typeof(AuthorizedUserDto)] = user;
        using var actor = principals.Change(new ClaimsPrincipal(
            new ClaimsIdentity([.. session.Claims, new Claim(AbpClaimTypes.UserId, user.Id.ToString()),
                new Claim(AbpClaimTypes.UserName, user.UserName)], LoginEndpoints.Cookie)));
        try
        {
            var result = await next(context);
            if (result is not IStatusCodeHttpResult { StatusCode: >= 400 }) await unit.CompleteAsync(ct);
            return result;
        }
        catch (Volo.Abp.BusinessException e) when (e.Code == IamErrorCodes.DuplicateRecord)
        {
            return Results.Conflict();
        }
        catch (Volo.Abp.Data.AbpDbConcurrencyException)
        {
            return Results.StatusCode(412);
        }
    }
}
