using Nexus.Application.Mappings;
using Riok.Mapperly.Abstractions;

namespace Nexus.Iam.Roles;

[Mapper(AutoUserMappings = false, RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public partial class DelegationPolicyMapper : ReadOnlyMapper<RowPolicy, DelegationPolicyDto>
{
    public DelegationPolicyMapper()
    {
    }

    public override partial DelegationPolicyDto Map(RowPolicy source);
}
