namespace Nexus.Iam.Roles;

public sealed class UpdateRoleInput
{
    private readonly string? _name;
    private readonly string[]? _permissions;

    public UpdateRoleInput(string? name, string[]? permissions)
    {
        _name = name;
        _permissions = permissions;
    }

    // 仅为兼容旧 JSON 请求保留。角色名称在创建后固定，更新只修改权限。
    public string? Name
    {
        get { return _name; }
    }

    public string[]? Permissions
    {
        get { return _permissions; }
    }
}
