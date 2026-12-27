using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Recognition;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Recognition;

[NexusConfiguration<FileDbContext>]
internal sealed class SchemeTrialConfiguration : IEntityTypeConfiguration<SchemeTrial>
{
    public SchemeTrialConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<SchemeTrial> builder)
    {
        builder.ToTable("SchemeTrials");
        builder.ConfigureByConvention();
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.HasOne<SchemeDraft>().WithMany().HasForeignKey(p => p.SchemeId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(p => p.Snapshot).HasColumnType("jsonb").HasConversion(
            snapshot => JsonSerializer.Serialize(snapshot, (JsonSerializerOptions?)null),
            payload => JsonSerializer.Deserialize<SchemeSnapshot>(payload, (JsonSerializerOptions?)null)!);
        builder.Property(p => p.Fields).HasColumnType("jsonb").HasConversion(
            fields => JsonSerializer.Serialize(fields, (JsonSerializerOptions?)null),
            payload => Array.AsReadOnly(JsonSerializer.Deserialize<FilenameField[]>(payload, (JsonSerializerOptions?)null)!));
    }
}
