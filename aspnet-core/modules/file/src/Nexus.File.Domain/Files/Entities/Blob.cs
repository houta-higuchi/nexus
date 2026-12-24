using Volo.Abp.Domain.Entities;

namespace Nexus.File.Files;

public class Blob : Entity<Guid>
{
    private Guid _storageId;
    private string _objectKey = null!;
    private string _sha256 = null!;
    private long _fileSize;

    private Blob()
    {
    }

    public Blob(Guid id, Guid storageId, string objectKey, string sha256, long fileSize) : base(id)
    {
        _storageId = storageId;
        _objectKey = objectKey;
        _sha256 = sha256;
        _fileSize = fileSize;
    }

    public Guid StorageId
    {
        get { return _storageId; }
        private set { _storageId = value; }
    }

    public string ObjectKey
    {
        get { return _objectKey; }
        private set { _objectKey = value; }
    }

    public string Sha256
    {
        get { return _sha256; }
        private set { _sha256 = value; }
    }

    public long FileSize
    {
        get { return _fileSize; }
        private set { _fileSize = value; }
    }
}
