using Volo.Abp.Domain.Entities;

namespace Nexus.File.Uploads;

public class UploadPart : Entity
{
    private Guid _uploadId;
    private int _partNumber;
    private long _size;
    private string _sha256 = null!;

    private UploadPart()
    {
    }

    public UploadPart(Guid uploadId, int partNumber, long size, string sha256)
    {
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

    public override object[] GetKeys() => [UploadId, PartNumber];
}
