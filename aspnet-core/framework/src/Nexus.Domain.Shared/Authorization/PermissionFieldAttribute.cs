namespace Nexus.Domain.Shared.Authorization;

[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class PermissionFieldAttribute : Attribute
{
    public readonly string Code;
    public readonly string Classification;

    public readonly string? Mask;

    public PermissionFieldAttribute(string code, string classification, string? mask = null)
    {
        Mask = mask;
        Code = code;
        Classification = classification;
    }
}
