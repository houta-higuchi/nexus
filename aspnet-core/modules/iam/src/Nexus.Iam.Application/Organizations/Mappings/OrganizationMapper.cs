using Nexus.Application.Mappings;
using Riok.Mapperly.Abstractions;

namespace Nexus.Iam.Organizations;

[Mapper(AutoUserMappings = false)]
public partial class OrganizationMapper : ReadOnlyMapper<Organization, OrganizationDto>
{
    public OrganizationMapper()
    {
    }

    public override partial OrganizationDto Map(Organization source);
}
