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
        var migration = settings["File:Authorization:Migration"];
        if (migration != null && (!environment.IsEnvironment("Testing") ||
            migration is not ("Workbench" or "Transfer")))
            throw new InvalidOperationException("File migration requires an isolated Testing deployment");
        Configure<UploadOptions>(options =>
        {
            options.NewFilesOnly = migration != null;
            options.AsyncCompletion = migration == null && settings.GetValue<bool>("File:AsyncUploadCompletion");
            options.AllowAnonymous =
                (environment.IsDevelopment() || environment.IsEnvironment("Testing")) &&
                settings.GetValue<bool>("File:AllowAnonymousUpload");
        });
    }
}
