using Riok.Mapperly.Abstractions;
using Volo.Abp.Mapperly;

namespace Nexus.Iam.Applications;

[Mapper(AutoUserMappings = false)]
public partial class ApplicationSummaryMapper : MapperBase<BusinessApplication, ApplicationSummaryDto>
{
    public ApplicationSummaryMapper()
    {
    }

    public override partial ApplicationSummaryDto Map(BusinessApplication source);

    public override void Map(BusinessApplication source, ApplicationSummaryDto destination)
    {
        throw new NotSupportedException("ApplicationSummaryDto is read-only.");
    }
}
