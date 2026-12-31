using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Recognition;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Recognition;

[NexusConfiguration<FileDbContext>]
internal sealed class SchemeVersionConfiguration : IEntityTypeConfiguration<SchemeVersion>
{
    public SchemeVersionConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<SchemeVersion> builder)
    {
        builder.ToTable("SchemeVersions");
        builder.ConfigureByConvention();
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.HasOne<SchemeDraft>().WithMany().HasForeignKey(p => p.SchemeId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(p => p.Snapshot).HasColumnType("jsonb").HasConversion(
            snapshot => JsonSerializer.Serialize(snapshot, (JsonSerializerOptions?)null),
            payload => JsonSerializer.Deserialize<SchemeSnapshot>(payload, (JsonSerializerOptions?)null)!);
        builder.HasAlternateKey(p => new { p.SchemeId, p.Revision });
    }
}
