using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Nexus.AspNetCore.Options;
using Nexus.TestBase;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;

namespace Nexus.AspNetCore.Tests;

[DependsOn(typeof(NexusAspNetCoreModule), typeof(NexusTestBaseModule))]
public class NexusAspNetCoreTestsModule : AbpModule
{
    public static readonly Guid TenantId = new Guid("6e292d57-6aac-4d21-96e1-cf54cc646498");

    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddScoped<ResolveTenant>();
        PreConfigure<NexusWebOptions>(options => options.ConfigureTenant = app => app.UseMiddleware<ResolveTenant>());
    }

    private sealed class ResolveTenant : IMiddleware
    {
        private readonly ICurrentTenant tenant;

        public ResolveTenant(ICurrentTenant tenant)
        {
            this.tenant = tenant;
        }

        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            using (tenant.Change(TenantId))
                await next(context);
        }
    }

    public NexusAspNetCoreTestsModule()
    {
    }
}
