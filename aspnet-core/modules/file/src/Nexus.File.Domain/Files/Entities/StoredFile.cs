using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;

namespace Nexus.File.Files;

public class StoredFile : FullAuditedAggregateRoot<Guid>
{
    private string _name = null!;
    private string? _description;
    private string _properties = null!;
    private Guid _currentVersionId;
    private int _currentVersionNumber;
    private long _tagRevision;

    private StoredFile()
    {
    }

    public StoredFile(Guid id, string name, string? description, string properties, Guid versionId) : base(id)
    {
        _name = name;
        _description = description;
        _properties = properties;
        _currentVersionId = versionId;
        _currentVersionNumber = 1;
        _tagRevision = 0;
    }

    public void RequireBaseVersion(int baseVersion)
    {
        if (CurrentVersionNumber != baseVersion) throw new BusinessException(UploadErrorCodes.VersionConflict);
    }

    public void Append(Guid versionId, int baseVersion)
    {
        RequireBaseVersion(baseVersion);
        _currentVersionNumber = checked(baseVersion + 1);
        _currentVersionId = versionId;
    }

    public string Name
    {
        get { return _name; }
        private set { _name = value; }
    }

    public string? Description
    {
        get { return _description; }
        private set { _description = value; }
    }

    public string Properties
    {
        get { return _properties; }
        private set { _properties = value; }
    }

    public Guid CurrentVersionId
    {
        get { return _currentVersionId; }
        private set { _currentVersionId = value; }
    }

    public int CurrentVersionNumber
    {
        get { return _currentVersionNumber; }
        private set { _currentVersionNumber = value; }
    }

    public long TagRevision
    {
        get { return _tagRevision; }
        private set { _tagRevision = value; }
    }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new BusinessException(UploadErrorCodes.InvalidUpload);
        _name = name;
    }

    public void ChangeTags()
    {
        _tagRevision = checked(_tagRevision + 1);
    }
}
