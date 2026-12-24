using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Files;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Files;

[NexusConfiguration<FileDbContext>]
internal sealed class StoredFileConfiguration : IEntityTypeConfiguration<StoredFile>
{
    public StoredFileConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<StoredFile> builder)
    {
        builder.ToTable("Files");
        builder.ConfigureByConvention();
        builder.Property<Guid[]?>("ManualDirectories");
        builder.HasIndex(f => new { f.DeletionTime, f.Id }).HasFilter("\"IsDeleted\"");
        builder.Property(f => f.Properties).HasColumnType("jsonb");
    }
}
