using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Nexus.Iam.Errors;
using Volo.Abp;
using Volo.Abp.Tracing;

namespace Nexus.Iam.HttpApi;

internal sealed class ManifestFilter : IAsyncActionFilter
{
    private readonly ICorrelationIdProvider _correlations;

    public ManifestFilter(ICorrelationIdProvider correlations)
    {
        _correlations = correlations;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        if (!context.ModelState.IsValid)
        {
            context.Result = Failure(context, IamErrorCodes.InvalidRequest);
            return;
        }
        var executed = await next();
        if (executed.Exception is BusinessException { Code: { } code })
        {
            executed.ExceptionHandled = true;
            executed.Result = Failure(context, code);
        }
    }

    private ObjectResult Failure(ActionExecutingContext context, string code) =>
        new ObjectResult(new { code, correlationId = _correlations.Get() ?? context.HttpContext.TraceIdentifier })
        {
            StatusCode = code switch
            {
                ManifestErrorCodes.InvalidPublisher => 401,
                ManifestErrorCodes.WrongOwner => 403,
                IamErrorCodes.InvalidRequest => 400,
                _ => 409
            }
        };
}
