using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Archives;
using Nexus.File.Tags;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Archives;

[NexusConfiguration<FileDbContext>]
internal sealed class ArchiveRuleItemConfiguration : IEntityTypeConfiguration<ArchiveRuleItem>
{
    public ArchiveRuleItemConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<ArchiveRuleItem> builder)
    {
        builder.ToTable("ArchiveRuleItems");
        builder.ConfigureByConvention();
        builder.HasKey(i => new { i.RuleId, i.SortOrder });
        builder.HasIndex(i => new { i.RuleId, i.TagId }).IsUnique();
        builder.HasOne<ArchiveRule>().WithMany().HasForeignKey(i => i.RuleId);
        builder.HasOne<Tag>().WithMany().HasForeignKey(i => i.TagId).OnDelete(DeleteBehavior.Restrict);
    }
}
