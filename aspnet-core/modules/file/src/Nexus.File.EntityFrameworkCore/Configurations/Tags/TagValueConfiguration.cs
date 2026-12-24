using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Tags;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Tags;

[NexusConfiguration<FileDbContext>]
internal sealed class TagValueConfiguration : IEntityTypeConfiguration<TagValue>
{
    public TagValueConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<TagValue> builder)
    {
        builder.ToTable("TagValues", table => table.HasCheckConstraint("CK_TagValues_Type",
            """("Type" = 'Category')"""));
        builder.ConfigureByConvention();
        builder.Property(t => t.Value).UseCollation("C");
        builder.HasIndex(t => new { t.TagId, t.Value }).IsUnique();
        builder.HasAlternateKey(t => new { t.TagId, t.Id });
        builder.HasOne<Tag>().WithMany().HasForeignKey(t => new { t.TagId, t.Type })
            .HasPrincipalKey(t => new { t.Id, t.Type }).OnDelete(DeleteBehavior.Restrict);
    }
}
