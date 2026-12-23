using Nexus.Iam.Applications;
using Riok.Mapperly.Abstractions;
using Volo.Abp.Mapperly;

namespace Nexus.Iam.Authentication;

[Mapper(AutoUserMappings = false)]
public partial class LoginApplicationMapper : MapperBase<BusinessApplication, LoginApplicationDto>
{
    public LoginApplicationMapper()
    {
    }

    [MapperIgnoreSource(nameof(BusinessApplication.Home))]
    public override partial LoginApplicationDto Map(BusinessApplication source);

    public override void Map(BusinessApplication source, LoginApplicationDto destination)
    {
        throw new NotSupportedException("LoginApplicationDto is read-only.");
    }
}
