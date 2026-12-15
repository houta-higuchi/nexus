using Volo.Abp.Domain;
using Volo.Abp.Modularity;

namespace Nexus.Iam;

[DependsOn(typeof(AbpDddDomainModule))]
public class IamDomainModule : AbpModule
{
}
