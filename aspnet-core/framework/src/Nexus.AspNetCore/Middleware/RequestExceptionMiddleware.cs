using Microsoft.AspNetCore.Diagnostics;
using System.Resources;
using Microsoft.AspNetCore.Localization;
using Volo.Abp.Http;
using Nexus.HttpClients.Requests;

namespace Nexus.AspNetCore.Middleware;

internal sealed class RequestExceptionMiddleware
{
    private static readonly ResourceManager Messages =
        new ResourceManager("Nexus.AspNetCore.Localization.RequestErrors", typeof(RequestExceptionMiddleware).Assembly);
    private readonly RequestDelegate next;
    private readonly bool ordinaryApi;

    public RequestExceptionMiddleware(RequestDelegate next, bool ordinaryApi)
    {
        this.next = next;
        this.ordinaryApi = ordinaryApi;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception error) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
        {
            context.Response.Clear();
            context.Response.StatusCode = error switch
            {
                BadHttpRequestException badRequest => badRequest.StatusCode,
                _ when ordinaryApi && DependencyFailure.IsUnavailable(error, context.RequestAborted) =>
                    StatusCodes.Status503ServiceUnavailable,
                _ => StatusCodes.Status500InternalServerError
            };
            if (context.Response.StatusCode >= 500)
                context.Features.Set<IExceptionHandlerFeature>(new ExceptionHandlerFeature { Error = error });
            if (ordinaryApi)
            {
                var key = context.Response.StatusCode switch
                {
                    StatusCodes.Status503ServiceUnavailable => "Unavailable",
                    StatusCodes.Status500InternalServerError => "InternalError",
                    _ => "InvalidRequest"
                };
                var culture = context.Features.Get<IRequestCultureFeature>()?.RequestCulture.UICulture;
                var message = Messages.GetString(key, culture) ?? key;
                await context.Response.WriteAsJsonAsync(new RemoteServiceErrorResponse(
                    new RemoteServiceErrorInfo(message)), context.RequestAborted);
            }
        }
    }
}
