namespace Nexus.Iam;

public sealed class RoleGrants
{
    private readonly Guid _id;
    private readonly string _name;
    private readonly string[] _permissions;

    public RoleGrants(Guid id, string name, string[] permissions)
    {
        _id = id;
        _name = name;
        _permissions = permissions;
    }

    public Guid Id
    {
        get { return _id; }
    }

    public string Name
    {
        get { return _name; }
    }

    public string[] Permissions
    {
        get { return _permissions; }
    }
}

public interface IRoleRepository
{
    Task<bool> AllExistAsync(string[] requested, CancellationToken ct);
    Task<string[]> AccessNamesAsync(int offset, int count, CancellationToken ct);
    Task<bool> AllApplicationsExistAsync(string[] requested, CancellationToken ct);
    Task<List<RoleGrants>> ListAsync(int page, CancellationToken ct);
    Task<string[]> ReplaceGrantsAsync(string name, string[] desired, CancellationToken ct);
    Task<List<string>> GrantsAsync(Guid userId, string code, CancellationToken ct);
    Task<List<BusinessApplication>> AccessibleAsync(Guid userId, int page, CancellationToken ct);
    Task<bool> IsActiveAsync(Guid id, CancellationToken ct);
}
