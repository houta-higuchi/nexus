using Volo.Abp.MultiTenancy;

namespace Nexus.AspNetCore.Middleware;

internal sealed class RequestTenantMiddleware : IMiddleware
{
    private readonly ICurrentTenant tenant;
    private Guid? id;
    private bool resolved;

    public RequestTenantMiddleware(ICurrentTenant tenant)
    {
        this.tenant = tenant;
    }

    public Guid? Id
    {
        get { return resolved ? id : tenant.Id; }
    }

    public Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        // Request logging runs after the tenant middleware has restored the outer scope.
        id = tenant.Id;
        resolved = true;
        return next(context);
    }
}
