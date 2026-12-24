using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Files;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Files;

[NexusConfiguration<FileDbContext>]
internal sealed class BlobThumbnailConfiguration : IEntityTypeConfiguration<BlobThumbnail>
{
    public BlobThumbnailConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<BlobThumbnail> builder)
    {
        builder.ToTable("BlobThumbnails");
        builder.ConfigureByConvention();
        builder.HasOne<Blob>().WithOne().HasForeignKey<BlobThumbnail>(t => t.Id).OnDelete(DeleteBehavior.Cascade);
    }
}
