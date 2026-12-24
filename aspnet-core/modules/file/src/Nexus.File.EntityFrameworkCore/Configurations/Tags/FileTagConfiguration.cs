using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Files;
using Nexus.File.Tags;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Tags;

[NexusConfiguration<FileDbContext>]
internal sealed class FileTagConfiguration : IEntityTypeConfiguration<FileTag>
{
    public FileTagConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<FileTag> builder)
    {
        builder.ToTable("FileTags", table => table.HasCheckConstraint("CK_FileTags_Type",
            """("Type" = 'Normal') = ("TagValueId" IS NULL)"""));
        builder.ConfigureByConvention();
        builder.HasIndex(t => new { t.TagId, t.FileId });
        builder.HasIndex(t => new { t.FileId, t.TagId, t.TagValueId }).IsUnique().AreNullsDistinct(false);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(t => t.FileId);
        builder.HasOne<Tag>().WithMany().HasForeignKey(t => new { t.TagId, t.Type })
            .HasPrincipalKey(t => new { t.Id, t.Type }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TagValue>().WithMany().HasForeignKey(t => new { t.TagId, t.TagValueId })
            .HasPrincipalKey(t => new { t.TagId, t.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
