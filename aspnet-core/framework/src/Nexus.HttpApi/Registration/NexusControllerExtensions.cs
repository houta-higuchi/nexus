using System.Reflection;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Nexus.Application.Contracts.Services;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Modularity;

namespace Nexus.HttpApi.Registration;

public static class NexusControllerExtensions
{
    public static void AddNexusControllers<TModule>(this IServiceCollection services)
        where TModule : AbpModule
    {
        services.AddControllers().AddApplicationPart(typeof(TModule).Assembly);
    }

    public static void AddNexusCrudControllers<TModule>(this IServiceCollection services)
        where TModule : AbpModule
    {
        services.AddNexusControllers<TModule>();
        services.Configure<AbpAspNetCoreMvcOptions>(options =>
            options.ConventionalControllers.Create(typeof(TModule).Assembly, setting =>
            {
                setting.TypePredicate = IsPublished;
                setting.ControllerModelConfigurer = RestrictActions;
            }));
    }

    private static bool IsPublished(Type service) =>
        service.GetCustomAttribute<RemoteServiceAttribute>(inherit: false)?.IsEnabled == true &&
        service.GetInterfaces().All(type => type.GetCustomAttribute<RemoteServiceAttribute>()?.IsEnabled != false) &&
        StandardContracts(service).Any();

    // 以具名业务契约声明的能力为准，避免从实现或其基类带出额外写操作。
    private static IEnumerable<Type> StandardContracts(Type service) => service.GetInterfaces()
        .Where(typeof(IApplicationService).IsAssignableFrom)
        .SelectMany(contract => contract.GetInterfaces())
        .Where(type => type.IsGenericType &&
            (type.GetGenericTypeDefinition() == typeof(INexusReadOnlyAppService<,,>) ||
             type.GetGenericTypeDefinition() == typeof(INexusCrudAppService<,,,,>)))
        .Distinct();

    private static void RestrictActions(ControllerModel controller)
    {
        var service = controller.ControllerType;
        var allowed = StandardContracts(service)
            .SelectMany(type => service.GetInterfaceMap(type).TargetMethods).ToHashSet();
        controller.Actions.RemoveAll(action => !allowed.Contains(action.ActionMethod));
    }
}
