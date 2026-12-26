namespace Nexus.Application.Contracts.Authorization;

[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class PermissionApiAttribute : Attribute
{
    public readonly string Code;
    public readonly string Name;
    public readonly string Operation;

    public PermissionApiAttribute(string code, string name, string operation)
    {
        Code = code;
        Name = name;
        Operation = operation;
    }
}
