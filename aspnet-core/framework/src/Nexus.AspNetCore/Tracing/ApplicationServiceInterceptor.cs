using System.Diagnostics;
using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Nexus.Observability.Configuration;
using Nexus.Observability.Extensions;
using Volo.Abp.Application.Services;
using Volo.Abp.Authorization;
using Volo.Abp.DynamicProxy;

namespace Nexus.AspNetCore.Tracing;

internal sealed class ApplicationServiceInterceptor : AbpInterceptor
{
    private const string Outcome = "nexus.application.outcome";
    private static readonly ActivitySource Source = new ActivitySource("Nexus.Application");
    private readonly TelemetryHost host;

    public ApplicationServiceInterceptor(TelemetryHost host)
    {
        this.host = host;
    }

    internal static void Register(IServiceCollection services)
    {
        var options = services.GetSingletonInstance<IOptions<ObservabilityOptions>>().Value;
        if (!options.Tracing || !options.ApplicationServices) return;

        services.AddTransient<ApplicationServiceInterceptor>();
        services.ConfigureNexusTelemetry(policy =>
        {
            policy.AllowAttribute(Outcome, value => value is "success" or "denied" or "failure");
            services.OnRegistered(context =>
            {
                var type = context.ImplementationType;
                if (!typeof(IApplicationService).IsAssignableFrom(type) ||
                    typeof(ControllerBase).IsAssignableFrom(type) || DynamicProxyIgnoreTypes.Contains(type)) return;

                context.Interceptors.TryAdd<ApplicationServiceInterceptor>();
                foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (IsOperation(method)) policy.AllowOperation($"{type.Name}.{method.Name}");
                }
            });
        });
    }

    private static bool IsOperation(MethodInfo method) =>
        !method.IsSpecialName && method.GetBaseDefinition().DeclaringType != typeof(object);

    public override async Task InterceptAsync(IAbpMethodInvocation invocation)
    {
        if (invocation.TargetObject is not { } target || !IsOperation(invocation.Method))
        {
            await invocation.ProceedAsync();
            return;
        }

        using var owner = host.Enter();
        var type = ProxyHelper.GetUnProxiedType(target);
        using var activity = Source.StartActivity($"{type.Name}.{invocation.Method.Name}");
        try
        {
            await invocation.ProceedAsync();
            activity?.SetTag(Outcome, "success").SetStatus(ActivityStatusCode.Ok);
        }
        catch (AbpAuthorizationException)
        {
            activity?.SetTag(Outcome, "denied");
            throw;
        }
        catch
        {
            activity?.SetTag(Outcome, "failure").SetStatus(ActivityStatusCode.Error);
            throw;
        }
    }
}
