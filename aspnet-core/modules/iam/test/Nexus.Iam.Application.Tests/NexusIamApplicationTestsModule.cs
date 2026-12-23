using Nexus.TestBase;
using Volo.Abp.Modularity;

namespace Nexus.Iam.Application.Tests;

[DependsOn(typeof(NexusTestBaseModule),
    typeof(NexusIamApplicationModule))]
public class NexusIamApplicationTestsModule : AbpModule
{
    public NexusIamApplicationTestsModule()
    {
    }
}
