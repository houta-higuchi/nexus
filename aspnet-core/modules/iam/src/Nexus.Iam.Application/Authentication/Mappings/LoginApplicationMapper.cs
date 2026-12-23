using Nexus.Iam.Applications;
using Riok.Mapperly.Abstractions;
using Nexus.Application.Mappings;

namespace Nexus.Iam.Authentication;

[Mapper(AutoUserMappings = false)]
public partial class LoginApplicationMapper : ReadOnlyMapper<BusinessApplication, LoginApplicationDto>
{
    public LoginApplicationMapper()
    {
    }

    [MapperIgnoreSource(nameof(BusinessApplication.Home))]
    public override partial LoginApplicationDto Map(BusinessApplication source);
}
