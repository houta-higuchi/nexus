using Nexus.Application.Mappings;
using Riok.Mapperly.Abstractions;

namespace Nexus.Iam.Organizations;

[Mapper(AutoUserMappings = false)]
public partial class MembershipMapper : ReadOnlyMapper<UserMembership, MembershipDto>
{
    public MembershipMapper()
    {
    }

    public override partial MembershipDto Map(UserMembership source);
}
