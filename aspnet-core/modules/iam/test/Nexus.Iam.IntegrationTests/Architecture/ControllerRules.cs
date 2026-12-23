using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.IntegrationTests.Architecture;

internal static class ControllerRules
{
    public static bool HasValidActions(Type controller)
    {
        if (controller.GetConstructors() is not [var constructor]) return false;
        var contracts = constructor.GetParameters().Select(p => p.ParameterType)
            .Where(t => typeof(IApplicationService).IsAssignableFrom(t)).ToArray();
        if (contracts.Length == 0 || contracts.Any(t => !t.IsInterface || t == typeof(IApplicationService) ||
            t.GetCustomAttribute<RemoteServiceAttribute>()?.IsEnabled == false))
            return false;

        var implemented = contracts.Where(t => t.IsAssignableFrom(controller))
            .SelectMany(t => controller.GetInterfaceMap(t).TargetMethods).ToHashSet();
        var actions = controller.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => !m.IsSpecialName && !m.IsGenericMethod && !m.IsAbstract &&
                !m.IsDefined(typeof(NonActionAttribute)) && m.GetBaseDefinition().DeclaringType != typeof(object));
        if (typeof(IDisposable).IsAssignableFrom(controller))
            actions = actions.Except(controller.GetInterfaceMap(typeof(IDisposable)).TargetMethods);
        return actions.All(m => implemented.Contains(m) || HasProtocolBinding(m));
    }

    private static bool HasProtocolBinding(MethodInfo action)
    {
        var result = action.ReturnType;
        if (result.IsGenericType && result.GetGenericTypeDefinition() == typeof(Task<>))
            result = result.GenericTypeArguments[0];
        return typeof(FileResult).IsAssignableFrom(result) || typeof(Stream).IsAssignableFrom(result) ||
            action.GetParameters().Any(p => typeof(IFormFile).IsAssignableFrom(p.ParameterType) ||
                typeof(Stream).IsAssignableFrom(p.ParameterType) || p.IsDefined(typeof(FromHeaderAttribute)));
    }
}
