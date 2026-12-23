using Nexus.Iam.Users;

namespace Nexus.Iam.Roles;

public sealed class RoleChange
{
    private readonly UserResult _result;
    private readonly string? _action;
    private readonly Guid? _id;
    private readonly string? _name;
    private readonly string[]? _before;
    private readonly string[]? _after;

    public RoleChange(
        UserResult result,
        string? action = null,
        Guid? id = null,
        string? name = null,
        string[]? before = null,
        string[]? after = null)
    {
        _result = result;
        _action = action;
        _id = id;
        _name = name;
        _before = before;
        _after = after;
    }

    public UserResult Result
    {
        get { return _result; }
    }

    public string? Action
    {
        get { return _action; }
    }

    public Guid? Id
    {
        get { return _id; }
    }

    public string? Name
    {
        get { return _name; }
    }

    public string[]? Before
    {
        get { return _before; }
    }

    public string[]? After
    {
        get { return _after; }
    }
}
