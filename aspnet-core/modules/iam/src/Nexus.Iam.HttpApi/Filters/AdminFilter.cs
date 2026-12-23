using System.Net.Http.Headers;
using System.Resources;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Volo.Abp;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;

namespace Nexus.Iam.HttpApi;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class IamPermissionAttribute : Attribute
{
    private readonly string[] names;

    public IamPermissionAttribute(params string[] names)
    {
        this.names = names;
    }

    public string[] Names
    {
        get { return names; }
    }

    private string? _deniedAction;

    public string? DeniedAction
    {
        get { return _deniedAction; }
        set { _deniedAction = value; }
    }
}

internal sealed class AdminFilter : IAsyncActionFilter
{
    private readonly IConfiguration configuration;
    private readonly IAdminAccess access;
    private readonly IHttpClientFactory clients;
    private readonly ICurrentPrincipalAccessor principals;
    private readonly IUnitOfWorkManager units;

    public AdminFilter(
        IConfiguration configuration,
        IAdminAccess access,
        IHttpClientFactory clients,
        ICurrentPrincipalAccessor principals,
        IUnitOfWorkManager units)
    {
        this.configuration = configuration;
        this.access = access;
        this.clients = clients;
        this.principals = principals;
        this.units = units;
    }

    private sealed class Session
    {
        private readonly Guid _sub;
        private readonly string _userName;

        public Session(Guid sub, string userName)
        {
            _sub = sub;
            _userName = userName;
        }

        public Guid Sub
        {
            get { return _sub; }
        }

        public string UserName
        {
            get { return _userName; }
        }
    }

    private static readonly ResourceManager Messages = new ResourceManager("Nexus.Iam.Domain.Shared.Localization.AdminMessages", typeof(IamErrorCodes).Assembly);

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
                IamErrorCodes.InvalidUser or IamErrorCodes.InvalidRole or IamErrorCodes.InvalidRegistration =>
                    new BadRequestObjectResult(new { code = e.Code, message = Messages.GetString(e.Code) }),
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

    private static IActionResult Conflict(string code) => new ConflictObjectResult(new { code, message = Messages.GetString(code) });

    private async Task<IActionResult> ExecuteAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var ct = http.RequestAborted;
        http.Response.Headers.CacheControl = "no-store";
        if (!AuthenticationHeaderValue.TryParse(http.Request.Headers.Authorization, out var token)
            || !token.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) || token.Parameter == null)
            return new UnauthorizedResult();
        if (!Uri.TryCreate(configuration["Issuer"], UriKind.Absolute, out var issuer) || issuer.Scheme != "https")
            return new StatusCodeResult(503);

        Session? session;
        try
        {
            using var client = clients.CreateClient("Issuer");
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(issuer, "auth/session?application=IAM"));
            request.Headers.Authorization = token;
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return new StatusCodeResult((int)response.StatusCode switch { 401 => 401, 403 => 403, _ => 503 });
            session = await response.Content.ReadFromJsonAsync<Session>(ct);
            if (session == null || session.Sub == Guid.Empty) return new UnauthorizedResult();
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException)
        {
            return new StatusCodeResult(503);
        }

        http.User = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(AbpClaimTypes.UserId, session.Sub.ToString()),
            new Claim(AbpClaimTypes.UserName, session.UserName)
        ], "Bearer"));
        using var principal = principals.Change(http.User);
        using var unit = units
            .Begin(isTransactional: !HttpMethods.IsGet(http.Request.Method));
        var policy = http.GetEndpoint()?.Metadata.GetMetadata<IamPermissionAttribute>();
        var effective = await access.PermissionsAsync(session.Sub, "IAM", ct);
        if (policy == null || !policy.Names.All(effective.Contains))
        {
            if (policy?.DeniedAction != null)
            {
                await access.RecordDenialAsync(policy.DeniedAction, http.Request.RouteValues["id"]?.ToString() ?? session.UserName);
                await unit.CompleteAsync(ct);
            }
            return new StatusCodeResult(403);
        }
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
