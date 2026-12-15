using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Modularity;

namespace Nexus.Iam;

[DependsOn(typeof(IamApplicationContractsModule), typeof(AbpAspNetCoreMvcModule))]
public class IamHttpApiModule : AbpModule
{
}
