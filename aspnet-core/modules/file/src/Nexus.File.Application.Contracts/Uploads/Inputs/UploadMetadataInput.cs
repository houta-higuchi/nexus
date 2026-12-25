using Nexus.File.Errors;
using Volo.Abp;
using Nexus.File.Tags;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nexus.File.Uploads;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UploadMetadataInput
{
    public static void ValidateMetadata(UploadMetadataInput? input)
    {
        if (input == null || input.FileName != null && string.IsNullOrWhiteSpace(input.FileName) ||
            input.Properties is { ValueKind: not JsonValueKind.Object } ||
            (input.FileId.HasValue
                ? input.FileId == Guid.Empty || input.BaseVersion is null or < 1 ||
                  input.Tags != null || input.DirectoryId.HasValue || input.FileName != null || input.Description != null || input.Properties != null
                : input.BaseVersion.HasValue || input.VersionDescription != null))
            throw new BusinessException(UploadErrorCodes.InvalidUpload);
        TagInput.ValidateItems(input.Tags);
    }

    private TagInput[]? _tags;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TagInput[]? Tags
    {
        get { return _tags; }
        init { _tags = value ?? throw new JsonException(); }
    }

    private Guid? _fileId;
    private Guid? _directoryId;
    private int? _baseVersion;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? DirectoryId
    {
        get { return _directoryId; }
        init { _directoryId = value; }
    }

    private string? _versionDescription;
    private readonly string? _requestId;
    private readonly string? _fileName;
    private readonly string? _description;
    private readonly JsonElement? _properties;

    public UploadMetadataInput(string? fileName, string? description, JsonElement? properties, string? requestId = null)
    {
        _requestId = requestId;
        _fileName = fileName;
        _description = description;
        _properties = properties;
    }

    // 空值不写入，保证新文件的首次创建快照与既有请求一致。
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? FileId
    {
        get { return _fileId; }
        init { _fileId = value ?? throw new JsonException(); }
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? BaseVersion
    {
        get { return _baseVersion; }
        init { _baseVersion = value ?? throw new JsonException(); }
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? VersionDescription
    {
        get { return _versionDescription; }
        init { _versionDescription = value ?? throw new JsonException(); }
    }

    public UploadMetadataInput WithBaseVersion(int baseVersion)
    {
        var updated = (UploadMetadataInput)MemberwiseClone();
        updated._baseVersion = baseVersion;
        return updated;
    }

    public string? RequestId
    {
        get { return _requestId; }
    }

    public string? FileName
    {
        get { return _fileName; }
    }

    public string? Description
    {
        get { return _description; }
    }

    public JsonElement? Properties
    {
        get { return _properties; }
    }

    public UploadMetadataInput WithTags(TagInput[]? tags)
    {
        var updated = (UploadMetadataInput)MemberwiseClone();
        updated._tags = tags;
        return updated;
    }
}
