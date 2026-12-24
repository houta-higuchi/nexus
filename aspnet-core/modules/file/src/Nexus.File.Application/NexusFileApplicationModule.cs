using Nexus.File.Uploads;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application;
using Volo.Abp.Modularity;

namespace Nexus.File;

[DependsOn(typeof(NexusFileDomainModule),
    typeof(NexusFileApplicationContractsModule),
    typeof(NexusApplicationModule))]
public class NexusFileApplicationModule : AbpModule
{
    public NexusFileApplicationModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddOptions<UploadRetention>()
            .Bind(context.Services.GetConfiguration().GetSection("File:UploadRetention"))
            .Validate(o => o.IdleHours > 0 && o.SessionDays > 0 && o.ResultDays > 0 && o.TerminalDays > 0)
            .ValidateOnStart();
        context.Services.AddMapperlyObjectMapper<NexusFileApplicationModule>();
    }
}
