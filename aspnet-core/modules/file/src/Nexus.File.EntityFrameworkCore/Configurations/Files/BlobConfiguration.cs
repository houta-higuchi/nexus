using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Files;
using Nexus.File.Storage;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Files;

[NexusConfiguration<FileDbContext>]
internal sealed class BlobConfiguration : IEntityTypeConfiguration<Blob>
{
    public BlobConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<Blob> builder)
    {
        builder.ToTable("Blobs");
        builder.ConfigureByConvention();
        builder.Property<DateTime?>("UnreferencedAt");
        builder.Property<bool>("Deleting").HasDefaultValue(false);
        builder.HasIndex("UnreferencedAt").HasFilter("\"UnreferencedAt\" IS NOT NULL");
        builder.HasOne<StorageInstance>().WithMany().HasForeignKey(b => b.StorageId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(b => new { b.StorageId, b.Sha256, b.FileSize }).IsUnique();
        builder.HasIndex(b => new { b.StorageId, b.ObjectKey }).IsUnique();
    }
}
