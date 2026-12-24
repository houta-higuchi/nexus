using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Archives;
using Nexus.File.Directories;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Archives;

[NexusConfiguration<FileDbContext>]
internal sealed class ArchiveRuleConfiguration : IEntityTypeConfiguration<ArchiveRule>
{
    public ArchiveRuleConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<ArchiveRule> builder)
    {
        builder.ToTable("ArchiveRules");
        builder.ConfigureByConvention();
        builder.HasOne<VirtualDirectory>().WithMany().HasForeignKey(r => r.RootDirectoryId).OnDelete(DeleteBehavior.Restrict);
    }
}
