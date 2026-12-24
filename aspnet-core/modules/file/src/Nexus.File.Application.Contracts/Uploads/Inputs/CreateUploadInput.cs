using System.Text.Json.Serialization;

namespace Nexus.File.Uploads;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateUploadInput
{
    private readonly string _originalFileName;
    private readonly long? _fileSize;
    private readonly string? _sha256;
    private readonly UploadMetadataInput? _metadata;

    public CreateUploadInput(string originalFileName, long? fileSize, string? sha256, UploadMetadataInput? metadata)
    {
        _originalFileName = originalFileName;
        _fileSize = fileSize;
        _sha256 = sha256;
        _metadata = metadata;
    }

    public string OriginalFileName
    {
        get { return _originalFileName; }
    }

    public long? FileSize
    {
        get { return _fileSize; }
    }

    public string? Sha256
    {
        get { return _sha256; }
    }

    public UploadMetadataInput? Metadata
    {
        get { return _metadata; }
    }
}
