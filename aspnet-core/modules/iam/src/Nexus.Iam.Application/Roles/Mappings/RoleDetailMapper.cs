using Nexus.Application.Mappings;
using Riok.Mapperly.Abstractions;

namespace Nexus.Iam.Roles;

[Mapper(AutoUserMappings = false, RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public partial class RoleDetailMapper : ReadOnlyMapper<RoleGrants, RoleDetailDto>
{
    public RoleDetailMapper()
    {
    }

    public override partial RoleDetailDto Map(RoleGrants source);
}
