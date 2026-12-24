using System.Text.Json.Serialization;

namespace Nexus.File.Uploads;

[JsonDerivedType(typeof(UploadResultDto))]
[JsonDerivedType(typeof(UploadSessionDto))]
public abstract class UploadLookupDto
{
    private readonly string _status;

    protected UploadLookupDto(string status)
    {
        _status = status;
    }

    public string Status
    {
        get { return _status; }
    }
}
