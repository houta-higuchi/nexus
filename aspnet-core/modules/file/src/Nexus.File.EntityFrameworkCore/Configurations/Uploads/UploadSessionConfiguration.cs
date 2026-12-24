using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Uploads;
using Nexus.File.Storage;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Uploads;

[NexusConfiguration<FileDbContext>]
internal sealed class UploadSessionConfiguration : IEntityTypeConfiguration<UploadSession>
{
    public UploadSessionConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<UploadSession> builder)
    {
        builder.ToTable("UploadSessions");
        builder.ConfigureByConvention();
        builder.Property<bool>("Cleaned").HasDefaultValue(false);
        builder.HasIndex(u => new { u.ExpiresAt, u.Id }).HasFilter("NOT \"Cleaned\"");
        builder.HasOne<StorageInstance>().WithMany().HasForeignKey(u => u.StorageId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(u => u.Metadata).HasColumnType("jsonb");
        builder.HasIndex(u => new { u.Status, u.ExpiresAt });
        builder.HasIndex(u => new { u.StorageId, u.ObjectKey }).IsUnique();
    }
}
