using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Files;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Files;

[NexusConfiguration<FileDbContext>]
internal sealed class FileVersionConfiguration : IEntityTypeConfiguration<FileVersion>
{
    public FileVersionConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<FileVersion> builder)
    {
        builder.ToTable("FileVersions");
        builder.ConfigureByConvention();
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(v => v.FileId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Blob>().WithMany().HasForeignKey(v => v.BlobId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(v => new { v.FileId, v.VersionNumber }).IsUnique();
        builder.HasIndex(v => v.BlobId);
    }
}
