using Volo.Abp.Application;
using Volo.Abp.Modularity;

namespace Nexus.Iam;

[DependsOn(typeof(IamDomainModule), typeof(AbpDddApplicationContractsModule))]
public class IamApplicationContractsModule : AbpModule
{
}
