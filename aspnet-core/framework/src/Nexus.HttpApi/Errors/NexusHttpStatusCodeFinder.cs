using Microsoft.AspNetCore.Diagnostics;
using System.ComponentModel.DataAnnotations;
using System.Net;
using Microsoft.Extensions.Options;
using Volo.Abp.AspNetCore.ExceptionHandling;
using Nexus.HttpClients.Requests;

namespace Nexus.HttpApi.Errors;

internal sealed class NexusHttpStatusCodeFinder : DefaultHttpExceptionStatusCodeFinder
{
    public NexusHttpStatusCodeFinder(IOptions<AbpExceptionHttpStatusCodeOptions> options) : base(options)
    {
    }

    public override HttpStatusCode GetStatusCode(HttpContext context, Exception exception)
    {
        var status = exception switch
        {
            ValidationException => HttpStatusCode.BadRequest,
            _ when DependencyFailure.IsUnavailable(exception, context.RequestAborted) => HttpStatusCode.ServiceUnavailable,
            _ => base.GetStatusCode(context, exception)
        };
        if ((int)status >= 500)
            context.Features.Set<IExceptionHandlerFeature>(new ExceptionHandlerFeature { Error = exception });
        return status;
    }
}
