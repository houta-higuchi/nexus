using Riok.Mapperly.Abstractions;
using Nexus.Application.Mappings;

namespace Nexus.Iam.Applications;

[Mapper(AutoUserMappings = false)]
public partial class ApplicationSummaryMapper : ReadOnlyMapper<BusinessApplication, ApplicationSummaryDto>
{
    public ApplicationSummaryMapper()
    {
    }

    public override partial ApplicationSummaryDto Map(BusinessApplication source);
}
