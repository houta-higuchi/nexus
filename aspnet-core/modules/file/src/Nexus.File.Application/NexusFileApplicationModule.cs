using Nexus.File.Recognition.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Nexus.File.Permissions;
using Volo.Abp.Application.Services;
using Volo.Abp.DependencyInjection;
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

    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        var services = context.Services;
        services.AddTransient<FileEntryInterceptor>();
        services.OnRegistered(registration =>
        {
            var type = registration.ImplementationType;
            if (type.Assembly == typeof(NexusFileApplicationModule).Assembly && typeof(IApplicationService).IsAssignableFrom(type))
                registration.Interceptors.TryAdd<FileEntryInterceptor>();
        });
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.TryAddTransient<ITagProfileAuthorization, ClosedTagProfileAuthorization>();
        context.Services.TryAddTransient<ISchemeVersionAuthorization, ClosedSchemeVersionAuthorization>();
        context.Services.TryAddTransient<ISchemeDraftAuthorization, ClosedSchemeDraftAuthorization>();
        context.Services.AddOptions<UploadRetention>()
            .Bind(context.Services.GetConfiguration().GetSection("File:UploadRetention"))
            .Validate(o => o.IdleHours > 0 && o.SessionDays > 0 && o.ResultDays > 0 && o.TerminalDays > 0)
            .ValidateOnStart();
        context.Services.AddMapperlyObjectMapper<NexusFileApplicationModule>();
    }
}
