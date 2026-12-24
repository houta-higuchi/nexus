using System.Net;
using Nexus.File.Errors;
using Nexus.HttpApi.Registration;
using Nexus.HttpApi;
using Volo.Abp.AspNetCore.ExceptionHandling;
using Volo.Abp.Modularity;

namespace Nexus.File.HttpApi;

[DependsOn(typeof(NexusFileApplicationContractsModule),
    typeof(NexusHttpApiModule))]
public class NexusFileHttpApiModule : AbpModule
{
    public NexusFileHttpApiModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<AbpExceptionHttpStatusCodeOptions>(options =>
        {
            options.Map(UploadErrorCodes.FileMissing, HttpStatusCode.NotFound);
            options.Map(UploadErrorCodes.VersionConflict, HttpStatusCode.Conflict);
            options.Map(UploadErrorCodes.UploadMissing, HttpStatusCode.NotFound);
            options.Map(UploadErrorCodes.UploadConflict, HttpStatusCode.Conflict);
            options.Map(UploadErrorCodes.InvalidUpload, HttpStatusCode.BadRequest);
            options.Map(UploadErrorCodes.DefaultStorageUnavailable, HttpStatusCode.ServiceUnavailable);
            options.Map(UploadErrorCodes.UploadUnavailable, HttpStatusCode.ServiceUnavailable);
        });
        context.Services.AddNexusControllers<NexusFileHttpApiModule>();
    }
}
