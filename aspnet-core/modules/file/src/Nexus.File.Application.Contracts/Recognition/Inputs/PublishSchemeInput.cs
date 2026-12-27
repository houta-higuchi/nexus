using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Nexus.File.Recognition;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class PublishSchemeInput
{
    private readonly long _revision;
    private readonly long _selectionRevision;
    private readonly Guid _trialId;

    public PublishSchemeInput(
        long revision,
        long selectionRevision,
        Guid trialId)
    {
        _revision = revision;
        _selectionRevision = selectionRevision;
        _trialId = trialId;
    }

    [Range(1, long.MaxValue)]
    public long Revision
    {
        get { return _revision; }
    }

    [Range(0, long.MaxValue)]
    public long SelectionRevision
    {
        get { return _selectionRevision; }
    }

    public Guid TrialId
    {
        get { return _trialId; }
    }
}
