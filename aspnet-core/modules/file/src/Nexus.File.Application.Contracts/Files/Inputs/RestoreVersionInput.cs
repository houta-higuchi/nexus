using System.Text.Json.Serialization;

namespace Nexus.File.Files;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class RestoreVersionInput
{
    private readonly int _baseVersion;

    public RestoreVersionInput(int baseVersion)
    {
        _baseVersion = baseVersion;
    }

    public int BaseVersion
    {
        get { return _baseVersion; }
    }

    public void ValidateVersion()
    {
        if (BaseVersion < 1) throw new Volo.Abp.BusinessException(Errors.UploadErrorCodes.InvalidUpload);
    }
}
