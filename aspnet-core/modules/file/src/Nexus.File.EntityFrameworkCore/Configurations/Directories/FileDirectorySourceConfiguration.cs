using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Directories;
using Nexus.File.Archives;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Directories;

[NexusConfiguration<FileDbContext>]
internal sealed class FileDirectorySourceConfiguration : IEntityTypeConfiguration<FileDirectorySource>
{
    public FileDirectorySourceConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<FileDirectorySource> builder)
    {
        builder.ToTable("FileDirectorySources", table => table.HasCheckConstraint("CK_FileDirectorySources_Source",
            """("RuleId" IS NULL AND "SourceType" = 'Manual') OR ("RuleId" IS NOT NULL AND "SourceType" = 'ArchiveRule')"""));
        builder.ConfigureByConvention();
        builder.HasOne<FileDirectory>().WithMany().HasForeignKey(s => s.FileDirectoryId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(s => new { s.FileDirectoryId, s.RuleId }).IsUnique().AreNullsDistinct(false);
        builder.HasOne<ArchiveRule>().WithMany().HasForeignKey(s => s.RuleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => new { s.RuleId, s.FileId }).HasFilter("\"RuleId\" IS NOT NULL");
    }
}
