namespace Nexus.Domain.Shared.Authorization;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class PermissionResourceAttribute : Attribute
{
    public readonly string Code;
    public readonly string Name;
    public readonly string Classification;
    public readonly string? Parent;

    public PermissionResourceAttribute(string code, string name, string classification, string? parent = null)
    {
        Code = code;
        Name = name;
        Classification = classification;
        Parent = parent;
    }
}
