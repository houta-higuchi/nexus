using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Files;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Files;

[NexusConfiguration<FileDbContext>]
internal sealed class FileOperationLogConfiguration : IEntityTypeConfiguration<FileOperationLog>
{
    public FileOperationLogConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<FileOperationLog> builder)
    {
        builder.ToTable("FileOperationLogs");
        builder.ConfigureByConvention();
        builder.HasIndex(x => new { x.FileId, x.OccurredAt, x.Id });
        builder.HasIndex(x => x.OccurredAt).HasFilter("\"Operation\" = 'Purged'");
    }
}
