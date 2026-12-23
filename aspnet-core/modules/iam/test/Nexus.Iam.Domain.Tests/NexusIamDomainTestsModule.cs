using Nexus.TestBase;
using Volo.Abp.Modularity;

namespace Nexus.Iam.Domain.Tests;

[DependsOn(typeof(NexusTestBaseModule),
    typeof(NexusIamDomainModule))]
public class NexusIamDomainTestsModule : AbpModule
{
    public NexusIamDomainTestsModule()
    {
    }
}
