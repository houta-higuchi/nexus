namespace Nexus.Iam.Roles;

public sealed class MyRoleScopesDto
{
    private readonly Dictionary<Guid, string> _organizations;
    private readonly Dictionary<string, Guid?[]> _permissions;

    public MyRoleScopesDto(Dictionary<Guid, string> organizations, Dictionary<string, Guid?[]> permissions)
    {
        _organizations = organizations;
        _permissions = permissions;
    }

    public Dictionary<Guid, string> Organizations { get { return _organizations; } }
    public Dictionary<string, Guid?[]> Permissions { get { return _permissions; } }
}
