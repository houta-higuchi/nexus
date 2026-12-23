namespace Nexus.Iam.HttpApi;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class IamPermissionAttribute : Attribute
{
    private readonly string[] names;

    public IamPermissionAttribute(params string[] names)
    {
        this.names = names;
    }

    public string[] Names
    {
        get { return names; }
    }

    private string? _deniedAction;

    public string? DeniedAction
    {
        get { return _deniedAction; }
        set { _deniedAction = value; }
    }
}
