using Nexus.Application.Mappings;
using Riok.Mapperly.Abstractions;

namespace Nexus.File.Tags;

[Mapper(AutoUserMappings = false)]
public partial class TagMapper : ReadOnlyMapper<Tag, TagDto>
{
    public TagMapper()
    {
    }

    [MapperIgnoreSource(nameof(Tag.NormalizedName))]
    [MapperIgnoreSource(nameof(Tag.MergeSource))]
    [MapperIgnoreSource(nameof(Tag.MergeTaskId))]
    public override partial TagDto Map(Tag source);
}
