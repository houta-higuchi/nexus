using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Archives;
using Nexus.File.Files;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Archives;

[NexusConfiguration<FileDbContext>]
internal sealed class ArchiveExceptionConfiguration : IEntityTypeConfiguration<ArchiveException>
{
    public ArchiveExceptionConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<ArchiveException> builder)
    {
        builder.ToTable("ArchiveExceptions");
        builder.ConfigureByConvention();
        builder.HasKey(e => new { e.RuleId, e.FileId });
        builder.HasOne<ArchiveRule>().WithMany().HasForeignKey(e => e.RuleId);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(e => e.FileId);
    }
}
