using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Archives;
using Nexus.File.Directories;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Archives;

[NexusConfiguration<FileDbContext>]
internal sealed class ArchiveRuleDirectoryConfiguration : IEntityTypeConfiguration<ArchiveRuleDirectory>
{
    public ArchiveRuleDirectoryConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<ArchiveRuleDirectory> builder)
    {
        builder.ToTable("ArchiveRuleDirectories");
        builder.ConfigureByConvention();
        builder.HasKey(d => new { d.RuleId, d.DirectoryId });
        builder.HasOne<ArchiveRule>().WithMany().HasForeignKey(d => d.RuleId);
        builder.HasOne<VirtualDirectory>().WithMany().HasForeignKey(d => d.DirectoryId).OnDelete(DeleteBehavior.Restrict);
    }
}
