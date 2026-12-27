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
        builder.ToTable("TagValues", table =>
        {
            table.HasCheckConstraint("CK_TagValues_Type", """("Type" = 'Category')""");
            table.HasCheckConstraint("CK_TagValues_ScopeId",
                """("ScopeId" <> '00000000-0000-0000-0000-000000000000'::uuid)""");
        });
        builder.ConfigureByConvention();
        builder.Property(t => t.Value).UseCollation("C");
        builder.HasIndex(t => new { t.TagId, t.ScopeId, t.Value }).IsUnique().AreNullsDistinct(false);
        builder.HasAlternateKey(t => new { t.TagId, t.Id });
        builder.HasOne<Tag>().WithMany().HasForeignKey(t => new { t.TagId, t.Type })
            .HasPrincipalKey(t => new { t.Id, t.Type }).OnDelete(DeleteBehavior.Restrict);
    }
}
