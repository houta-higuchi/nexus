using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Tasks;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Tasks;

[NexusConfiguration<FileDbContext>]
internal sealed class FileTaskConfiguration : IEntityTypeConfiguration<FileTask>
{
    public FileTaskConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<FileTask> builder)
    {
        builder.ToTable("FileTasks");
        builder.ConfigureByConvention();
        builder.Property(t => t.TargetId).HasColumnName("FileId");
        builder.HasIndex(t => t.FinishedAt).HasFilter("\"FinishedAt\" IS NOT NULL");
        builder.HasIndex(t => new { t.CreationTime, t.Id });
        builder.HasIndex(t => new { t.Type, t.Status });
        builder.HasIndex(t => new { t.Type, t.AvailableAt, t.CreationTime, t.Id })
            .HasFilter("\"Status\" IN ('Pending', 'Running')");
        builder.HasIndex(t => new { t.Type, t.TargetId }).IsUnique()
            .HasFilter("\"Type\" = 'UploadMerge' AND \"Status\" IN ('Pending', 'Running')");
    }
}
