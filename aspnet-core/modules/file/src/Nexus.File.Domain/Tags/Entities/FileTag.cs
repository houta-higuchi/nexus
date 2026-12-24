using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Domain.Entities;

namespace Nexus.File.Tags;

public class FileTag : Entity<Guid>
{
    private Guid _fileId;
    private Guid _tagId;
    private string _type;
    private Guid? _tagValueId;

    private FileTag()
    {
        _type = null!;
    }

    public FileTag(Guid id, Guid fileId, Tag tag, TagValue? value) : base(id)
    {
        tag.ValidateValue(value?.Value);
        if (value != null && value.TagId != tag.Id) throw new BusinessException(TagErrorCodes.Invalid);
        _fileId = fileId;
        _tagId = tag.Id;
        _type = tag.Type;
        _tagValueId = value?.Id;
    }

    public Guid FileId
    {
        get { return _fileId; }
        private set { _fileId = value; }
    }

    public Guid TagId
    {
        get { return _tagId; }
        private set { _tagId = value; }
    }

    public string Type
    {
        get { return _type; }
        private set { _type = value; }
    }

    public Guid? TagValueId
    {
        get { return _tagValueId; }
        private set { _tagValueId = value; }
    }
}
