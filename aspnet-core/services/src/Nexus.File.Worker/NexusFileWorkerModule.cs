using Nexus.File.Worker.Thumbnails;
using Nexus.File.Files;
using Nexus.File.Tags;
using Nexus.File.Archives;
using Nexus.File.Directories;
using Nexus.File.Tasks;
using Nexus.File.Uploads;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.Worker.BackgroundServices;
using Nexus.BackgroundWorkers;
using Nexus.Configuration.Nacos;
using Nexus.File.EntityFrameworkCore;
using Nexus.File.Storage;
using Volo.Abp.Autofac;
using Volo.Abp.Modularity;

namespace Nexus.File.Worker;

[DependsOn(typeof(NexusBackgroundWorkersModule),
    typeof(NexusConfigurationNacosModule),
    typeof(NexusFileApplicationModule),
    typeof(NexusFileEntityFrameworkCoreModule),
    typeof(NexusFileStorageModule),
    typeof(AbpAutofacModule))]
public class NexusFileWorkerModule : AbpModule
{
    public NexusFileWorkerModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddOptions<ArchiveOptions>()
            .Bind(context.Services.GetConfiguration().GetSection("File:Worker:Archive"))
            .Validate(o => o.BatchSize is >= 1 and <= 1000).ValidateOnStart();
        context.Services.AddScoped<IFileTaskHandler, ArchiveHandler>();
        context.Services.AddScoped<IFileTaskHandler, RecalculateHandler>();
        context.Services.AddScoped<IFileTaskHandler, UploadMergeHandler>();
        context.Services.AddScoped<IThumbnailEncoder, ThumbnailEncoder>();
        context.Services.AddScoped<IFileTaskHandler, ThumbnailHandler>();
        context.Services.AddOptions<BatchFilesOptions>()
            .Bind(context.Services.GetConfiguration().GetSection("File:Worker:BatchFiles"))
            .Validate(o => o.BatchSize is >= 1 and <= 1000).ValidateOnStart();
        context.Services.AddScoped<DirectoryDeletionHandler>();
        context.Services.AddScoped<IFileTaskHandler, BatchFilesHandler>();
        context.Services.AddScoped<IFileTaskHandler, MergeTagsHandler>();
        context.Services.AddOptions<FileRetention>()
            .Bind(context.Services.GetConfiguration().GetSection("File:Worker:Cleanup"))
            .Validate(o => o.IntervalSeconds > 0 && o.RecycleDays > 0 && o.HistoryDays > 0 && o.TaskDays > 0)
            .ValidateOnStart();
        context.Services.AddScoped<IFileTaskHandler, CleanupHandler>();
        FileSchedule.Register(context.Services, context.Services.GetConfiguration());
    }
}
