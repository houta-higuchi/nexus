using Nexus.Iam.HttpApi.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Nexus.Domain.Shared.Localization;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Volo.Abp;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;

namespace Nexus.Iam.HttpApi;

internal sealed class AdminFilter : IAsyncActionFilter
{
    private readonly AdminSession session;
    private readonly IAdminOperationAccess access;
    private readonly ICurrentPrincipalAccessor principals;
    private readonly IUnitOfWorkManager units;
    private readonly ErrorMessages<NexusIamDomainSharedModule> messages;

    public AdminFilter(
        AdminSession session,
        IAdminOperationAccess access,
        ICurrentPrincipalAccessor principals,
        IUnitOfWorkManager units,
        ErrorMessages<NexusIamDomainSharedModule> messages)
    {
        this.session = session;
        this.access = access;
        this.principals = principals;
        this.units = units;
        this.messages = messages;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ActionExecutedContext? executed = null;
        IActionResult result;
        try
        {
            result = await ExecuteAsync(context, async () => executed = await next());
        }
        catch (BusinessException e) when (e.Code?.StartsWith("Nexus.Iam:", StringComparison.Ordinal) == true)
        {
            result = e.Code switch
            {
                IamErrorCodes.Missing => new NotFoundResult(),
                IamErrorCodes.InvalidRequest => new BadRequestResult(),
                UserErrorCodes.InvalidUser or RoleErrorCodes.InvalidRole or RegistrationErrorCodes.InvalidRegistration =>
                    new BadRequestObjectResult(new { code = e.Code, message = messages.Get(e.Code) }),
                _ => Conflict(e.Code)
            };
        }
        catch (Volo.Abp.Authorization.AbpAuthorizationException)
        {
            result = new StatusCodeResult(403);
        }
        catch (Volo.Abp.Data.AbpDbConcurrencyException)
        {
            result = Conflict(IamErrorCodes.ConcurrencyConflict);
        }
        if (executed == null)
            context.Result = result;
        else
        {
            executed.ExceptionHandled = true;
            executed.Result = result;
        }
    }

    private IActionResult Conflict(string code) => new ConflictObjectResult(new { code, message = messages.Get(code) });

    private async Task<IActionResult> ExecuteAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var ct = http.RequestAborted;
        http.Response.Headers.CacheControl = "no-store";
        var status = await session.AuthenticateAsync(http, http.Request.Headers.Authorization);
        if (status != 200) return new StatusCodeResult(status);
        using var principal = principals.Change(http.User);
        using var unit = units
            .Begin(isTransactional: !HttpMethods.IsGet(http.Request.Method));
        if (context.ActionDescriptor is not ControllerActionDescriptor action)
            return new StatusCodeResult(403);
        // A gateway operation can only narrow the actual endpoint's authorization.
        if (http.Request.Headers.TryGetValue("X-Nexus-Operation", out var operation)
            && (operation.Count != 1 || operation[0] != AdminRoutes.Code(action)))
            return new StatusCodeResult(403);
        Guid? target = Guid.TryParse(http.Request.RouteValues["id"]?.ToString(), out var id) ? id : null;
        Guid? selected = null;
        if (action.ControllerTypeInfo.IsDefined(typeof(IamEndpointAttribute), true) &&
            http.Request.Query.TryGetValue("organizationId", out var organization))
        {
            if (organization.Count != 1 || !Guid.TryParseExact(organization[0], "D", out var parsed))
                return new BadRequestResult();
            selected = parsed;
        }
        return await access.ExecuteEndpointAsync(action.MethodInfo, target, ct,
            () => InvokeAsync(context, next, unit, ct), selected);
    }

    private static async Task<IActionResult> InvokeAsync(ActionExecutingContext context, ActionExecutionDelegate next,
        IUnitOfWork unit, CancellationToken ct)
    {
        if (!context.ModelState.IsValid) return new BadRequestResult();
        var executed = await next();
        if (executed.Exception != null && !executed.ExceptionHandled)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(executed.Exception).Throw();
        }
        if (executed.Result is not Microsoft.AspNetCore.Mvc.Infrastructure.IStatusCodeActionResult { StatusCode: >= 400 })
            await unit.CompleteAsync(ct);
        return executed.Result is null or EmptyResult ? new NoContentResult() : executed.Result;
    }
}
