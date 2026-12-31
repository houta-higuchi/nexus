namespace Nexus.Domain.Shared.Authorization;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class PermissionResourceAttribute : Attribute
{
    public readonly string Code;
    public readonly string Name;
    public readonly string Classification;
    public readonly string? Parent;

    private string? _foreignKey;
    private string? _parentKey;

    public string? ForeignKey
    {
        get { return _foreignKey; }
        set { _foreignKey = value; }
    }

    public string? ParentKey
    {
        get { return _parentKey; }
        set { _parentKey = value; }
    }

    public PermissionResourceAttribute(string code, string name, string classification, string? parent = null)
    {
        Code = code;
        Name = name;
        Classification = classification;
        Parent = parent;
    }
}
