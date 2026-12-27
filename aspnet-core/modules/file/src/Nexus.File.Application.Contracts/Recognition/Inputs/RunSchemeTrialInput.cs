using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Nexus.File.Recognition;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class RunSchemeTrialInput
{
    private readonly long _revision;
    private readonly string _filename;

    public RunSchemeTrialInput(
        long revision,
        string filename)
    {
        _revision = revision;
        _filename = filename;
    }

    [Range(1, long.MaxValue)]
    public long Revision
    {
        get { return _revision; }
    }

    [Required, StringLength(SchemeDraftLimits.MaxFilenameLength)]
    public string Filename
    {
        get { return _filename; }
    }
}
