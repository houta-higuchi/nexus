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
            options.Map(FileAccessErrorCodes.ScopeDenied, HttpStatusCode.Forbidden);
            options.Map(FileSearchErrorCodes.Invalid, HttpStatusCode.BadRequest);
            options.Map(PreviewErrorCodes.Unsupported, HttpStatusCode.UnsupportedMediaType);
            options.Map(PreviewErrorCodes.TooLarge, HttpStatusCode.RequestEntityTooLarge);
            options.Map(PreviewErrorCodes.Timeout, HttpStatusCode.GatewayTimeout);
            options.Map(PreviewErrorCodes.Failed, HttpStatusCode.BadGateway);
            options.Map(PreviewErrorCodes.Disabled, HttpStatusCode.ServiceUnavailable);
            options.Map(StorageErrorCodes.Invalid, HttpStatusCode.BadRequest);
            options.Map(StorageErrorCodes.Conflict, HttpStatusCode.Conflict);
            options.Map(StorageErrorCodes.Missing, HttpStatusCode.NotFound);
            options.Map(UploadErrorCodes.SessionUnavailable, HttpStatusCode.ServiceUnavailable);
            options.Map(FileTaskErrorCodes.Denied, HttpStatusCode.Forbidden);
            options.Map(FileTaskErrorCodes.Missing, HttpStatusCode.NotFound);
            options.Map(FileTaskErrorCodes.Conflict, HttpStatusCode.Conflict);
            options.Map(FileTaskErrorCodes.Invalid, HttpStatusCode.BadRequest);
            options.Map(ArchiveErrorCodes.Maintained, HttpStatusCode.Conflict);
            options.Map(ArchiveErrorCodes.Invalid, HttpStatusCode.BadRequest);
            options.Map(ArchiveErrorCodes.Missing, HttpStatusCode.NotFound);
            options.Map(ArchiveErrorCodes.Conflict, HttpStatusCode.Conflict);
            options.Map(TagErrorCodes.MergeConflict, HttpStatusCode.Conflict);
            options.Map(TagErrorCodes.RevisionConflict, HttpStatusCode.Conflict);
            options.Map(TagErrorCodes.Invalid, HttpStatusCode.BadRequest);
            options.Map(TagErrorCodes.Missing, HttpStatusCode.NotFound);
            options.Map(TagErrorCodes.Disabled, HttpStatusCode.Conflict);
            options.Map(TagErrorCodes.Duplicate, HttpStatusCode.Conflict);
            options.Map(TagErrorCodes.InUse, HttpStatusCode.Conflict);
            options.Map(DirectoryErrorCodes.NotEmpty, HttpStatusCode.Conflict);
            options.Map(DirectoryErrorCodes.ManualSourceRequired, HttpStatusCode.Conflict);
            options.Map(DirectoryErrorCodes.Deleting, HttpStatusCode.Conflict);
            options.Map(DirectoryErrorCodes.Missing, HttpStatusCode.NotFound);
            options.Map(DirectoryErrorCodes.InvalidName, HttpStatusCode.BadRequest);
            options.Map(DirectoryErrorCodes.Cycle, HttpStatusCode.Conflict);
            options.Map(DirectoryErrorCodes.DuplicateName, HttpStatusCode.Conflict);
            options.Map(UploadErrorCodes.FileMissing, HttpStatusCode.NotFound);
            options.Map(UploadErrorCodes.VersionConflict, HttpStatusCode.Conflict);
            options.Map(UploadErrorCodes.UploadMissing, HttpStatusCode.NotFound);
            options.Map(UploadErrorCodes.UploadConflict, HttpStatusCode.Conflict);
            options.Map(UploadErrorCodes.InvalidUpload, HttpStatusCode.BadRequest);
            options.Map(UploadErrorCodes.DefaultStorageUnavailable, HttpStatusCode.ServiceUnavailable);
            options.Map(UploadErrorCodes.UploadUnavailable, HttpStatusCode.ServiceUnavailable);
        });
        context.Services.AddScoped<Nexus.File.FileReads.IFileReadRequest, FileReadRequest>();
        context.Services.AddScoped<Nexus.File.FileReads.IIndexReadRequest, IndexReadRequest>();
        context.Services.AddScoped<Nexus.File.VersionGrants.IFileLauncher, FileLauncher>();
        context.Services.AddScoped<Nexus.File.VersionGrants.IVersionGrantRequest, VersionGrantRequest>();
        context.Services.AddScoped<Nexus.File.Permissions.IFileEntry, FileEntry>();
        context.Services.AddScoped<Nexus.File.Tasks.IFileBatchRequest, FileBatchRequest>();
        context.Services.AddScoped<Nexus.File.Assistant.IAssistantFileRequest, AssistantFileRequest>();
        context.Services.AddNexusControllers<NexusFileHttpApiModule>();
    }
}
