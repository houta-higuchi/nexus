using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Nexus.HttpApi.Registration;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Entities;

namespace Nexus.Architecture.Tests.Rules;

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

    public static bool HasValidPublication(Type contract, Type service, IEnumerable<Type> controllers)
    {
        var explicitControllers = controllers.Where(contract.IsAssignableFrom).ToArray();
        var publication = service.GetCustomAttribute<RemoteServiceAttribute>(inherit: false)?.IsEnabled;
        if (contract.GetCustomAttribute<RemoteServiceAttribute>()?.IsEnabled == false)
            return publication == false && explicitControllers.Length == 0;
        if (publication.HasValue)
            return explicitControllers.Length == 0 && NexusControllerExtensions.CanPublish(contract, service);
        return explicitControllers is [var controller] && HasValidActions(controller) &&
            controller.GetConstructors().Single().GetParameters().Any(p => p.ParameterType == contract);
    }

    public static bool HasValidContract(Type contract)
    {
        var visited = new HashSet<Type>();
        return contract.GetInterfaces().Append(contract).SelectMany(t => t.GetMethods())
            .All(m => Safe(m.ReturnType) && m.GetParameters().All(p => Safe(p.ParameterType)));

        bool Safe(Type type)
        {
            if (!visited.Add(type)) return true;
            if (typeof(IEntity).IsAssignableFrom(type) || typeof(IQueryable).IsAssignableFrom(type))
                return false;
            if (type.HasElementType) return Safe(type.GetElementType()!);
            if (!type.GenericTypeArguments.All(Safe)) return false;
            if (type.Assembly.GetName().Name?.StartsWith("Nexus.") != true) return true;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public;
            return type.GetProperties(flags).All(p => Safe(p.PropertyType)) &&
                type.GetFields(flags).All(f => Safe(f.FieldType));
        }
    }
}
