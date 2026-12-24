using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Storage;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Storage;

[NexusConfiguration<FileDbContext>]
internal sealed class StorageInstanceConfiguration : IEntityTypeConfiguration<StorageInstance>
{
    public StorageInstanceConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<StorageInstance> builder)
    {
        builder.ToTable("StorageInstances");
        builder.ConfigureByConvention();
        builder.HasIndex(s => s.BoundLocation).IsUnique();
        builder.HasIndex(s => s.IsDefault).IsUnique().HasFilter("\"IsDefault\"");
        builder.HasData(new StorageInstance(Guid.Parse("019e3b68-62a1-7890-a231-123456789abc"), "File:DiskRoot"));
    }
}
