using Nexus.Application.Mappings;
using Riok.Mapperly.Abstractions;

namespace Nexus.Iam.Roles;

[Mapper(AutoUserMappings = false, RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public partial class ScopedRoleMapper : ReadOnlyMapper<ScopedRoleAssignment, ScopedRoleDto>
{
    public ScopedRoleMapper()
    {
    }

    public override partial ScopedRoleDto Map(ScopedRoleAssignment source);
}
