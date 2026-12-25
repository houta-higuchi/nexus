using Nexus.Iam.Errors;
using Volo.Abp;

namespace Nexus.Iam.Organizations;

public sealed class Organization
{
    private readonly Guid _id;
    private readonly string _name;
    private readonly string _kind;
    private Guid? _parentId;
    private int _version = 1;
    private bool _enabled = true;

    internal Organization(Guid id, string name, string kind, Guid? parentId)
    {
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(name) || name.Length > 100 ||
            string.IsNullOrWhiteSpace(kind) || kind.Length > 32)
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        _id = id;
        _name = name.Trim();
        _kind = kind.Trim();
        _parentId = parentId;
    }

    public int Version { get { return _version; } private set { _version = value; } }

    public void RequireVersion(int expected)
    {
        if (_version != expected) throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
    }

    public bool Enabled { get { return _enabled; } internal set { _enabled = value; _version++; } }
    public Guid Id { get { return _id; } }
    public string Name { get { return _name; } }
    public string Kind { get { return _kind; } }
    public Guid? ParentId { get { return _parentId; } internal set { _parentId = value; _version++; } }
}
