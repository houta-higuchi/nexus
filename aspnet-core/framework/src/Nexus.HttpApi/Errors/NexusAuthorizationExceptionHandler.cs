using Volo.Abp.AspNetCore.ExceptionHandling;
using Volo.Abp.Authorization;
using Volo.Abp.Http;

namespace Nexus.HttpApi.Errors;

internal sealed class NexusAuthorizationExceptionHandler : DefaultAbpAuthorizationExceptionHandler
{
    private readonly IExceptionToErrorInfoConverter _converter;

    public NexusAuthorizationExceptionHandler(IExceptionToErrorInfoConverter converter)
    {
        _converter = converter;
    }

    public override async Task HandleAsync(AbpAuthorizationException exception, HttpContext httpContext)
    {
        await base.HandleAsync(exception, httpContext);
        var response = httpContext.Response;
        if (!response.HasStarted && response.StatusCode is 401 or 403 && response.ContentLength == null)
            await response.WriteAsJsonAsync(new RemoteServiceErrorResponse(_converter.Convert(exception)),
                httpContext.RequestAborted);
    }
}
