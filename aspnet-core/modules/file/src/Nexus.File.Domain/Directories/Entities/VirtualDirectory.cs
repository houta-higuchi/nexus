using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;

namespace Nexus.File.Directories;

public class VirtualDirectory : CreationAuditedEntity<Guid>
{
    private bool _manuallyConfigured;

    public bool ManuallyConfigured
    {
        get { return _manuallyConfigured; }
        private set { _manuallyConfigured = value; }
    }

    private Guid? _parentId;
    private string _name = null!;
    private string _creationSource = null!;

    private VirtualDirectory()
    {
    }

    public VirtualDirectory(Guid id, Guid? parentId, string name, bool automatic = false) : base(id)
    {
        ValidateName(name);
        _parentId = parentId;
        _name = name;
        _creationSource = automatic ? "ArchiveRule" : "Manual";
    }

    public Guid? ParentId
    {
        get { return _parentId; }
        private set { _parentId = value; }
    }

    public string Name
    {
        get { return _name; }
        private set { _name = value; }
    }

    public string CreationSource
    {
        get { return _creationSource; }
        private set { _creationSource = value; }
    }

    public void Relocate(IReadOnlyList<Guid> parentPath, string name)
    {
        ValidateName(name);
        if (parentPath.Contains(Id)) throw new BusinessException(DirectoryErrorCodes.Cycle);
        _manuallyConfigured = true;
        _parentId = parentPath.Count == 0 ? null : parentPath[^1];
        _name = name;
    }

    public void RequireAvailable(VirtualDirectory? existing)
    {
        if (existing != null && existing.Id != Id && existing.ParentId == ParentId && existing.Name == Name)
            throw new BusinessException(DirectoryErrorCodes.DuplicateName);
    }

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 512 || name.Contains('/') || name.Contains('\0'))
            throw new BusinessException(DirectoryErrorCodes.InvalidName);
    }
}
