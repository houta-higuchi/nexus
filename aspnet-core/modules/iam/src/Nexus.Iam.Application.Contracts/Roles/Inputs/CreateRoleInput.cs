using Nexus.Iam.Errors;
using Volo.Abp;

namespace Nexus.Iam.Roles;

public sealed class CreateRoleInput
{
    private readonly string? _name;
    private readonly string[]? _permissions;

    public CreateRoleInput(string? name, string[]? permissions)
    {
        _name = name;
        _permissions = permissions;
    }

    // 由应用服务在授权后调用，保留无权请求和输入错误各自的响应。
    public void Validate()
    {
        if (Name?.Trim() is not { Length: > 0 and <= RoleLimits.MaxNameLength } || Permissions == null)
            throw new BusinessException(RoleErrorCodes.InvalidRole);
    }

    public string? Name
    {
        get { return _name; }
    }

    public string[]? Permissions
    {
        get { return _permissions; }
    }
}
