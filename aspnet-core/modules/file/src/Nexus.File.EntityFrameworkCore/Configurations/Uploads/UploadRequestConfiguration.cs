using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Uploads;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Uploads;

[NexusConfiguration<FileDbContext>]
internal sealed class UploadRequestConfiguration : IEntityTypeConfiguration<UploadRequest>
{
    public UploadRequestConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<UploadRequest> builder)
    {
        builder.ToTable("UploadRequests");
        builder.ConfigureByConvention();
        builder.HasIndex(r => r.Key).IsUnique();
        builder.HasIndex(r => r.ExpiresAt);
    }
}
