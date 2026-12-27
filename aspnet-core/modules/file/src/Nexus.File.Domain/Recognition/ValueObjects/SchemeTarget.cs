using Nexus.File.Errors;
using Nexus.File.Tags;
using Volo.Abp;

namespace Nexus.File.Recognition;

public sealed class SchemeTarget
{
    private readonly Guid _tagId;
    private readonly long _revision;
    private readonly TagRecognitionDefinition _definition;

    public SchemeTarget(
        Guid tagId,
        long revision,
        TagRecognitionDefinition definition)
    {
        _tagId = tagId;
        _revision = revision;
        _definition = definition;
    }

    public static SchemeTarget From(Tag tag, TagRecognitionProfile? profile)
    {
        if (profile == null || profile.Id != tag.Id || !profile.Definition.Enabled ||
            tag.Type != "Category" || !tag.IsEnabled || tag.MergeSource)
            throw new BusinessException(SchemeDraftErrorCodes.TargetUnavailable);
        return new SchemeTarget(tag.Id, profile.Revision, profile.Definition);
    }

    public Guid TagId
    {
        get { return _tagId; }
    }

    public long Revision
    {
        get { return _revision; }
    }

    public TagRecognitionDefinition Definition
    {
        get { return _definition; }
    }
}
