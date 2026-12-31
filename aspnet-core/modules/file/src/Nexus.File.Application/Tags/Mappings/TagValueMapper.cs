using Nexus.Application.Mappings;
using Riok.Mapperly.Abstractions;

namespace Nexus.File.Tags;

[Mapper(AutoUserMappings = false)]
public partial class TagValueMapper : ReadOnlyMapper<TagValue, TagValueDto>
{
    public TagValueMapper()
    {
    }

    [MapperIgnoreSource(nameof(TagValue.Type))]
    [MapperIgnoreSource(nameof(TagValue.ScopeId))]
    public override partial TagValueDto Map(TagValue source);
}
