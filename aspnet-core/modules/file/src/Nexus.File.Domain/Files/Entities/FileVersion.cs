using Volo.Abp.Domain.Entities.Auditing;

namespace Nexus.File.Files;

public class FileVersion : CreationAuditedEntity<Guid>
{
    private string? _description;
    private Guid _fileId;
    private int _versionNumber;
    private Guid _blobId;
    private string _originalFileName = null!;
    private string _extension = null!;
    private string _contentType = null!;

    private FileVersion()
    {
    }

    public FileVersion(StoredFile file, Guid blobId, string originalFileName, string contentType, string? description = null)
        : base(file.CurrentVersionId)
    {
        _fileId = file.Id;
        _versionNumber = file.CurrentVersionNumber;
        _blobId = blobId;
        _originalFileName = originalFileName;
        _extension = Path.GetExtension(originalFileName);
        _contentType = contentType;
        _description = description;
    }

    public string? Description
    {
        get { return _description; }
        private set { _description = value; }
    }

    public Guid FileId
    {
        get { return _fileId; }
        private set { _fileId = value; }
    }

    public int VersionNumber
    {
        get { return _versionNumber; }
        private set { _versionNumber = value; }
    }

    public Guid BlobId
    {
        get { return _blobId; }
        private set { _blobId = value; }
    }

    public string OriginalFileName
    {
        get { return _originalFileName; }
        private set { _originalFileName = value; }
    }

    public string Extension
    {
        get { return _extension; }
        private set { _extension = value; }
    }

    public string ContentType
    {
        get { return _contentType; }
        private set { _contentType = value; }
    }
}
