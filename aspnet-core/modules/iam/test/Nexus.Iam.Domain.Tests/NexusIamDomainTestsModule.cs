using Nexus.Iam.TestBase;
using Volo.Abp.Modularity;

namespace Nexus.Iam.Domain.Tests;

[DependsOn(typeof(NexusIamTestBaseModule),
    typeof(NexusIamDomainModule))]
public class NexusIamDomainTestsModule : AbpModule
{
    public NexusIamDomainTestsModule()
    {
    }
}
