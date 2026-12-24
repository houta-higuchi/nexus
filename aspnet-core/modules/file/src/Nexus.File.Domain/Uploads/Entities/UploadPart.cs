using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Domain.Entities;

namespace Nexus.File.Uploads;

public class UploadPart : Entity
{
    private Guid _uploadId;
    private int _partNumber;
    private long _size;
    private string _sha256 = null!;
    private string? _objectKey;

    public string? ObjectKey
    {
        get { return _objectKey; }
        private set { _objectKey = value; }
    }

    private UploadPart()
    {
    }

    public UploadPart(Guid uploadId, int partNumber, long size, string sha256, string? objectKey = null)
    {
        _objectKey = objectKey;
        _uploadId = uploadId;
        _partNumber = partNumber;
        _size = size;
        _sha256 = sha256;
    }

    public Guid UploadId
    {
        get { return _uploadId; }
        private set { _uploadId = value; }
    }

    public int PartNumber
    {
        get { return _partNumber; }
        private set { _partNumber = value; }
    }

    public long Size
    {
        get { return _size; }
        private set { _size = value; }
    }

    public string Sha256
    {
        get { return _sha256; }
        private set { _sha256 = value; }
    }

    public void VerifyReplay(UploadPart candidate)
    {
        if (candidate.Size != Size || candidate.Sha256 != Sha256)
            throw new BusinessException(UploadErrorCodes.UploadConflict);
    }

    public override object[] GetKeys() => [UploadId, PartNumber];
}
