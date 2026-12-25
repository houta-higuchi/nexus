using System.Text.Json.Serialization;

namespace Nexus.File.Uploads;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateUploadInput
{
    private readonly string? _contentType;

    public string? ContentType
    {
        get { return _contentType; }
    }

    public long RequireFileSize()
    {
        if (string.IsNullOrWhiteSpace(OriginalFileName) || FileSize is null or < 0 or > UploadLimits.MaxFileSize ||
            Sha256 != null && (Sha256.Length != 64 || !Sha256.All(char.IsAsciiHexDigit)) ||
            ContentType != null && (ContentType.Length > 255 || ContentType.Contains('*') ||
                !System.Net.Http.Headers.MediaTypeHeaderValue.TryParse(ContentType, out var media) ||
                media.MediaType != ContentType))
            throw new Volo.Abp.BusinessException(Errors.UploadErrorCodes.InvalidUpload);
        return FileSize.Value;
    }

    private readonly string _originalFileName;
    private readonly long? _fileSize;
    private readonly string? _sha256;
    private readonly UploadMetadataInput? _metadata;

    public CreateUploadInput(string originalFileName, long? fileSize, string? sha256, UploadMetadataInput? metadata,
        string? contentType = null)
    {
        _contentType = contentType;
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
