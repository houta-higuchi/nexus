using Nexus.Iam.TestBase;
using Volo.Abp.Modularity;

namespace Nexus.Iam.Application.Tests;

[DependsOn(typeof(NexusIamTestBaseModule),
    typeof(NexusIamApplicationModule))]
public class NexusIamApplicationTestsModule : AbpModule
{
    public NexusIamApplicationTestsModule()
    {
    }
}
