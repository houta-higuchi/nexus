using System.Text.Json.Serialization;
using Nexus.File.Tags;

namespace Nexus.File.Files;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ReplaceFileTagsInput
{
    private readonly long? _tagRevision;
    private readonly TagInput[] _tags;

    public ReplaceFileTagsInput(long? tagRevision, TagInput[] tags)
    {
        _tagRevision = tagRevision;
        _tags = tags;
    }

    public long? TagRevision
    {
        get { return _tagRevision; }
    }

    public TagInput[] Tags
    {
        get { return _tags; }
    }

    public void ValidateTags()
    {
        if (Tags == null || TagRevision is null or < 0) throw new Volo.Abp.BusinessException(Errors.TagErrorCodes.Invalid);
        TagInput.ValidateItems(Tags);
    }
}
