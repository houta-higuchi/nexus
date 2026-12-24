using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Uploads;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Uploads;

[NexusConfiguration<FileDbContext>]
internal sealed class UploadPartConfiguration : IEntityTypeConfiguration<UploadPart>
{
    public UploadPartConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<UploadPart> builder)
    {
        builder.ToTable("UploadParts");
        builder.ConfigureByConvention();
        builder.HasKey(p => new { p.UploadId, p.PartNumber });
        builder.HasOne<UploadSession>().WithMany().HasForeignKey(p => p.UploadId);
    }
}
