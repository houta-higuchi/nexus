namespace Nexus.Domain.Shared.Authorization;

[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class PermissionFieldAttribute : Attribute
{
    public readonly string Code;
    public readonly string Classification;

    public PermissionFieldAttribute(string code, string classification)
    {
        Code = code;
        Classification = classification;
    }
}
