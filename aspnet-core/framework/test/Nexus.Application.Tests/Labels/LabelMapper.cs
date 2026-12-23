using Nexus.Application.Mappings;
using Riok.Mapperly.Abstractions;

namespace Nexus.Application.Tests.Labels;

[Mapper(AutoUserMappings = false)]
public partial class LabelMapper : ReadOnlyMapper<Label, LabelDto>
{
    public LabelMapper()
    {
    }

    [MapperIgnoreSource(nameof(Label.InternalNote))]
    public override partial LabelDto Map(Label source);
}
