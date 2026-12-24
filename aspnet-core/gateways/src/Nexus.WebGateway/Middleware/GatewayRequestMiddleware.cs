using Microsoft.AspNetCore.Diagnostics;
using System.Text.Json;
using Nexus.Bff.Endpoints;

namespace Nexus.WebGateway.Middleware;

internal sealed class GatewayRequestMiddleware
{
    private readonly RequestDelegate next;
    private readonly Uri home;

    public GatewayRequestMiddleware(RequestDelegate next, Uri home)
    {
        this.next = next;
        this.home = home;
    }

    public async Task InvokeAsync(HttpContext ctx)
    {
        var request = ctx.Request;
        if (!request.IsHttps || !string.Equals(request.Host.Value, home.Authority, StringComparison.OrdinalIgnoreCase))
        {
            ctx.Response.StatusCode = 400;
            return;
        }
        if (request.Path != BackchannelEndpoint.Path && !HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method) &&
            (request.Headers.Origin != home.GetLeftPart(UriPartial.Authority) ||
             request.Headers["X-Nexus-CSRF"] != "1"))
        {
            ctx.Response.StatusCode = 403;
            return;
        }
        try
        {
            await next(ctx);
        }
        catch (Exception error) when (!ctx.Response.HasStarted && !ctx.RequestAborted.IsCancellationRequested &&
            (error is StackExchange.Redis.RedisException or TimeoutException or HttpRequestException
                or OperationCanceledException or JsonException || error.GetBaseException() is StackExchange.Redis.RedisException))
        {
            ctx.Features.Set<IExceptionHandlerFeature>(new ExceptionHandlerFeature { Error = error });
            ctx.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            ctx.Response.Headers.CacheControl = "no-store";
        }
    }
}
