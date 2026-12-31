using Nexus.File.Recognition;
using Nexus.File.Archives;
using Nexus.File.Tags;
using Nexus.File.Directories;
using Microsoft.EntityFrameworkCore;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Files;
using Nexus.File.Storage;
using Nexus.File.Tasks;
using Nexus.File.Uploads;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.File.EntityFrameworkCore;

[ConnectionStringName("File")]
public class FileDbContext : AbpDbContext<FileDbContext>
{
    public FileDbContext(DbContextOptions<FileDbContext> options) : base(options)
    {
    }

    public DbSet<ArchiveRule> ArchiveRules
    {
        get { return Set<ArchiveRule>(); }
    }

    public DbSet<ArchiveRuleItem> ArchiveRuleItems
    {
        get { return Set<ArchiveRuleItem>(); }
    }

    public DbSet<ArchiveException> ArchiveExceptions
    {
        get { return Set<ArchiveException>(); }
    }

    public DbSet<ArchiveRuleDirectory> ArchiveRuleDirectories
    {
        get { return Set<ArchiveRuleDirectory>(); }
    }

    public DbSet<SchemeVersion> SchemeVersions
    {
        get { return Set<SchemeVersion>(); }
    }

    public DbSet<SchemeTrial> SchemeTrials
    {
        get { return Set<SchemeTrial>(); }
    }

    public DbSet<SchemeDraft> SchemeDrafts
    {
        get { return Set<SchemeDraft>(); }
    }

    public DbSet<TagRecognitionProfile> TagRecognitionProfiles
    {
        get { return Set<TagRecognitionProfile>(); }
    }

    public DbSet<Tag> Tags
    {
        get { return Set<Tag>(); }
    }

    public DbSet<TagValue> TagValues
    {
        get { return Set<TagValue>(); }
    }

    public DbSet<FileTag> FileTags
    {
        get { return Set<FileTag>(); }
    }

    public DbSet<VirtualDirectory> Directories
    {
        get { return Set<VirtualDirectory>(); }
    }

    public DbSet<FileDirectory> FileDirectories
    {
        get { return Set<FileDirectory>(); }
    }

    public DbSet<FileDirectorySource> FileDirectorySources
    {
        get { return Set<FileDirectorySource>(); }
    }

    public DbSet<StorageInstance> StorageInstances
    {
        get { return Set<StorageInstance>(); }
    }

    public DbSet<FileOperationLog> FileOperationLogs
    {
        get { return Set<FileOperationLog>(); }
    }

    public DbSet<StoredFile> Files
    {
        get { return Set<StoredFile>(); }
    }

    public DbSet<FileVersion> FileVersions
    {
        get { return Set<FileVersion>(); }
    }

    public DbSet<BlobThumbnail> BlobThumbnails
    {
        get { return Set<BlobThumbnail>(); }
    }

    public DbSet<Blob> Blobs
    {
        get { return Set<Blob>(); }
    }

    public DbSet<UploadSession> UploadSessions
    {
        get { return Set<UploadSession>(); }
    }

    public DbSet<UploadRequest> UploadRequests
    {
        get { return Set<UploadRequest>(); }
    }

    public DbSet<UploadPart> UploadParts
    {
        get { return Set<UploadPart>(); }
    }

    public DbSet<TaskFailure> TaskFailures
    {
        get { return Set<TaskFailure>(); }
    }

    public DbSet<FileTask> FileTasks
    {
        get { return Set<FileTask>(); }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyNexusConfigurations<FileDbContext>();
        // 旧协议无法表达范围。统一限制详情、检索、全量替换、归档与索引来源。
        builder.Entity<FileTag>().HasQueryFilter("UnscopedLinks", link => link.TagValueId == null ||
            TagValues.Any(value => value.Id == link.TagValueId && value.ScopeId == null));
    }
}
