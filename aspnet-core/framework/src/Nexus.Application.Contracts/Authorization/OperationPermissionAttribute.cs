using System.Reflection;

namespace Nexus.Application.Contracts.Authorization;

[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class OperationPermissionAttribute : Attribute
{
    private readonly string[] _permissions;
    private string? _deniedAction;

    public OperationPermissionAttribute(params string[] permissions)
    {
        _permissions = permissions ?? [];
    }

    public string? DeniedAction
    {
        get { return _deniedAction; }
        set { _deniedAction = value; }
    }

    public IReadOnlyList<string> Permissions
    {
        get { return Array.AsReadOnly(_permissions); }
    }

    public bool IsGranted(IEnumerable<string> granted) =>
        IsDefined() && _permissions.All(permission => granted.Contains(permission, StringComparer.Ordinal));

    public static OperationPermissionAttribute? Find<TContract>(string methodName)
    {
        var methods = typeof(TContract).GetMethods().Where(method => method.Name == methodName).Take(2).ToArray();
        return methods.Length == 1 ? Read(methods[0]) : null;
    }

    public static OperationPermissionAttribute? FindForImplementation<TService>(MethodInfo action)
    {
        var declaration = FindContract<TService>(action);
        return declaration == null ? null : Read(declaration);
    }

    public static MethodInfo? FindContract<TService>(MethodInfo action)
    {
        if (action.DeclaringType is not { IsClass: true } type)
            return null;

        MethodInfo? declaration = null;
        foreach (var contract in type.GetInterfaces().Where(typeof(TService).IsAssignableFrom))
        {
            var map = type.GetInterfaceMap(contract);
            var index = Array.IndexOf(map.TargetMethods, action);
            if (index < 0) continue;
            if (declaration != null) return null;
            declaration = map.InterfaceMethods[index];
        }
        return declaration;
    }

    private bool IsDefined() => _permissions.Length > 0 && !_permissions.Any(string.IsNullOrWhiteSpace);

    private static OperationPermissionAttribute? Read(MethodInfo method)
    {
        var requirement = method.GetCustomAttribute<OperationPermissionAttribute>();
        return requirement?.IsDefined() == true ? requirement : null;
    }
}
