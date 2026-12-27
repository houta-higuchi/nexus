using Nexus.File.Errors;
using Volo.Abp;
using Nexus.File.Tags;
using Volo.Abp.Domain.Entities;

namespace Nexus.File.Recognition;

public sealed class TagRecognitionProfile : Entity<Guid>
{
    private long _revision;
    private TagRecognitionDefinition _definition = null!;

    private TagRecognitionProfile()
    {
    }

    public TagRecognitionProfile(Tag tag, TagRecognitionDefinition definition, long expectedRevision) : base(tag.Id)
    {
        Revise(tag, definition, expectedRevision);
    }

    public void Revise(Tag tag, TagRecognitionDefinition definition, long expectedRevision)
    {
        if (Id != tag.Id || _revision != expectedRevision)
            throw new BusinessException(TagProfileErrorCodes.Conflict);
        tag.RequireIdle();
        tag.RequireEnabled(null);
        if (tag.Id == Guid.Empty || definition == null ||
            tag.Type == "Normal" && (definition.Cardinality != "Single" || definition.AllowNewValues || definition.Pattern != null))
            throw new BusinessException(TagProfileErrorCodes.Invalid);
        _definition = definition;
        _revision++;
    }

    public long Revision
    {
        get { return _revision; }
        private set { _revision = value; }
    }

    public TagRecognitionDefinition Definition
    {
        get { return _definition; }
        private set { _definition = value; }
    }
}
