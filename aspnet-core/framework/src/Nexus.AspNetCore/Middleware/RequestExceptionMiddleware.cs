using Volo.Abp.Http;

namespace Nexus.AspNetCore.Middleware;

internal sealed class RequestExceptionMiddleware
{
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
            context.Response.StatusCode = error is BadHttpRequestException badRequest
                ? badRequest.StatusCode
                : StatusCodes.Status500InternalServerError;
            if (ordinaryApi)
            {
                var message = context.Response.StatusCode == 500 ? "Internal server error." : "Invalid request.";
                await context.Response.WriteAsJsonAsync(new RemoteServiceErrorResponse(
                    new RemoteServiceErrorInfo(message)), context.RequestAborted);
            }
        }
    }
}
