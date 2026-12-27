using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexus.BackgroundWorkers.Configuration;
using Nexus.BackgroundWorkers.Scheduling;
using Nexus.File.Tasks;

namespace Nexus.File.Worker.BackgroundServices;

internal sealed class FileSchedule
{
    private readonly TimeSpan _lease;
    private readonly Dictionary<FileTaskGroup, int> _limits = new Dictionary<FileTaskGroup, int>();

    private FileSchedule(IConfiguration configuration)
    {
        var section = configuration.GetSection("File:Worker");
        _lease = TimeSpan.FromSeconds(section.GetValue("LeaseSeconds", 60));
        if (_lease.TotalSeconds < 1) throw new InvalidOperationException("Invalid File:Worker:LeaseSeconds");
        var groups = section.GetSection("Groups");
        if (!groups.Exists())
        {
            foreach (var group in Enum.GetValues<FileTaskGroup>())
            {
                _limits[group] = group switch
                {
                    FileTaskGroup.Archive => 4,
                    FileTaskGroup.BatchFiles or FileTaskGroup.Thumbnail or FileTaskGroup.UploadMerge => 2,
                    _ => 1
                };
            }
        }
        foreach (var child in groups.GetChildren())
        {
            if (!Enum.TryParse<FileTaskGroup>(child.Key, true, out var group) || !Enum.IsDefined(group) ||
                !int.TryParse(child.Value, out var limit) || limit < 0)
                throw new InvalidOperationException($"Invalid group {child.Path}");
            _limits.Add(group, limit);
        }
    }

    public TimeSpan Lease
    {
        get { return _lease; }
    }

    public int Limit(FileTaskGroup group) => _limits.GetValueOrDefault(group);

    public static void Register(IServiceCollection services, IConfiguration configuration)
    {
        var schedule = new FileSchedule(configuration);
        services.AddSingleton(schedule);
        services.AddScoped<FileTaskRunner>();
        services.AddScoped<FileGroupDispatcher>();
        var period = TimeSpan.FromMilliseconds(configuration.GetValue("File:Worker:PollMilliseconds", 1000));
        void Add<TJob>(FileTaskGroup group) where TJob : class, IPeriodicJob
        {
            if (schedule.Limit(group) == 0) return;
            services.AddNexusPeriodicWorker<TJob>(options =>
            {
                options.Period = period;
                options.UseTransactionalUnitOfWork = false;
            });
        }
        if (configuration["File:Authorization:Attachment:ExpireEnabled"] == "true" ||
            configuration["File:Authorization:Statistics:ExpireEnabled"] == "true")
        {
            services.AddHttpClient("ExpiryIssuer").RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() =>
                new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
            services.AddNexusPeriodicWorker<AssistantExpiryJob>(o =>
            {
                o.Period = TimeSpan.FromMinutes(1);
                o.UseTransactionalUnitOfWork = false;
            });
        }
        if (configuration["File:Source:Enabled"] == "true")
        {
            services.AddScoped<Nexus.File.FileReads.ISourceTransport, SourceTransport>();
            services.AddHttpClient("SourceIssuer").ConfigurePrimaryHttpMessageHandler(() =>
                new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
            services.AddNexusPeriodicWorker<SourceDispatchJob>(o => o.Period = period);
        }
        Add<ArchiveJob>(FileTaskGroup.Archive);
        Add<RecalculateJob>(FileTaskGroup.Recalculate);
        Add<MergeTagsJob>(FileTaskGroup.MergeTags);
        Add<ThumbnailJob>(FileTaskGroup.Thumbnail);
        Add<BatchFilesJob>(FileTaskGroup.BatchFiles);
        Add<CleanupJob>(FileTaskGroup.Cleanup);
        Add<UploadMergeJob>(FileTaskGroup.UploadMerge);
    }

    private sealed class ArchiveJob : FileGroupJob
    {
        public ArchiveJob(FileGroupDispatcher dispatcher) : base(dispatcher, FileTaskGroup.Archive)
        {
        }
    }

    private sealed class RecalculateJob : FileGroupJob
    {
        public RecalculateJob(FileGroupDispatcher dispatcher) : base(dispatcher, FileTaskGroup.Recalculate)
        {
        }
    }

    private sealed class MergeTagsJob : FileGroupJob
    {
        public MergeTagsJob(FileGroupDispatcher dispatcher) : base(dispatcher, FileTaskGroup.MergeTags)
        {
        }
    }

    private sealed class ThumbnailJob : FileGroupJob
    {
        public ThumbnailJob(FileGroupDispatcher dispatcher) : base(dispatcher, FileTaskGroup.Thumbnail)
        {
        }
    }

    private sealed class BatchFilesJob : FileGroupJob
    {
        public BatchFilesJob(FileGroupDispatcher dispatcher) : base(dispatcher, FileTaskGroup.BatchFiles)
        {
        }
    }

    private sealed class CleanupJob : FileGroupJob
    {
        public CleanupJob(FileGroupDispatcher dispatcher) : base(dispatcher, FileTaskGroup.Cleanup)
        {
        }
    }

    private sealed class UploadMergeJob : FileGroupJob
    {
        public UploadMergeJob(FileGroupDispatcher dispatcher) : base(dispatcher, FileTaskGroup.UploadMerge)
        {
        }
    }
}
