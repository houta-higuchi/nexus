using System.ComponentModel.DataAnnotations;
using System.Net;
using Microsoft.Extensions.Options;
using Volo.Abp.AspNetCore.ExceptionHandling;

namespace Nexus.HttpApi.Errors;

internal sealed class NexusHttpStatusCodeFinder : DefaultHttpExceptionStatusCodeFinder
{
    public NexusHttpStatusCodeFinder(IOptions<AbpExceptionHttpStatusCodeOptions> options) : base(options)
    {
    }

    public override HttpStatusCode GetStatusCode(HttpContext context, Exception exception) =>
        exception switch
        {
            ValidationException => HttpStatusCode.BadRequest,
            HttpRequestException or TimeoutException => HttpStatusCode.ServiceUnavailable,
            _ => base.GetStatusCode(context, exception)
        };
}
