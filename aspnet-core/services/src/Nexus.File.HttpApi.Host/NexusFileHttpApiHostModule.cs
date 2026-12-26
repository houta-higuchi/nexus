using Nexus.File.Permissions;
using Nexus.File.Uploads;
using Nexus.AspNetCore;
using Nexus.Configuration.Nacos;
using Nexus.File.EntityFrameworkCore;
using Nexus.File.Storage;
using Volo.Abp.Autofac;
using Volo.Abp.Modularity;

namespace Nexus.File.HttpApi.Host;

[DependsOn(typeof(NexusAspNetCoreModule),
    typeof(NexusFileHttpApiModule),
    typeof(NexusConfigurationNacosModule),
    typeof(NexusFileApplicationModule),
    typeof(NexusFileEntityFrameworkCoreModule),
    typeof(NexusFileStorageModule),
    typeof(AbpAutofacModule))]
public class NexusFileHttpApiHostModule : AbpModule
{
    public NexusFileHttpApiHostModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var environment = context.Services.GetHostingEnvironment();
        var settings = context.Services.GetConfiguration();
        if (settings["File:Authorization:Migration"] != null)
            throw new InvalidOperationException("File migration settings were retired. Publish FileCutover first.");
        var retired = FileCutover.IsRetired(settings);
        if (retired && !environment.IsEnvironment("Testing"))
            throw new InvalidOperationException("File migration requires an isolated Testing deployment");
        Configure<UploadOptions>(options =>
        {
            options.NewFilesOnly = retired;
            options.AsyncCompletion = !retired && settings.GetValue<bool>("File:AsyncUploadCompletion");
            options.AllowAnonymous =
                (environment.IsDevelopment() || environment.IsEnvironment("Testing")) &&
                settings.GetValue<bool>("File:AllowAnonymousUpload");
        });
    }
}
