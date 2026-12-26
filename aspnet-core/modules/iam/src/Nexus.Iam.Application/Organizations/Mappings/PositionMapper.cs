using Nexus.Application.Mappings;
using Riok.Mapperly.Abstractions;

namespace Nexus.Iam.Organizations;

[Mapper(AutoUserMappings = false)]
public partial class PositionMapper : ReadOnlyMapper<Position, PositionDto>
{
    public PositionMapper()
    {
    }

    public override partial PositionDto Map(Position source);
}
