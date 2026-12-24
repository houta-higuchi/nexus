using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Tags;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Tags;

[NexusConfiguration<FileDbContext>]
internal sealed class TagConfiguration : IEntityTypeConfiguration<Tag>
{
    public TagConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<Tag> builder)
    {
        builder.ToTable("Tags", table => table.HasCheckConstraint("CK_Tags_Type",
            """("Type" IN ('Normal', 'Category'))"""));
        builder.ConfigureByConvention();
        builder.Property(t => t.NormalizedName).UseCollation("C");
        builder.HasIndex(t => t.NormalizedName).IsUnique();
        builder.HasAlternateKey(t => new { t.Id, t.Type });
    }
}
