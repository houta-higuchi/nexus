using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Recognition;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Recognition;

[NexusConfiguration<FileDbContext>]
internal sealed class SchemeDraftConfiguration : IEntityTypeConfiguration<SchemeDraft>
{
    public SchemeDraftConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<SchemeDraft> builder)
    {
        builder.ToTable("SchemeDrafts", table =>
            table.HasCheckConstraint("CK_SchemeDrafts_Revision", "\"Revision\" > 0"));
        builder.ConfigureByConvention();
        builder.Property(p => p.Id).HasColumnName("SchemeId").ValueGeneratedNever();
        builder.Property(p => p.Revision).IsConcurrencyToken();
        builder.Property(p => p.SelectionRevision).IsConcurrencyToken().HasDefaultValue(0L);
        builder.HasOne<SchemeVersion>().WithMany()
            .HasForeignKey(p => new { p.Id, p.CurrentRevision })
            .HasPrincipalKey(p => new { p.SchemeId, p.Revision })
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(p => p.Scheme).HasColumnType("jsonb").HasConversion(
            definition => JsonSerializer.Serialize(definition, (JsonSerializerOptions?)null),
            payload => JsonSerializer.Deserialize<FilenameScheme>(payload, (JsonSerializerOptions?)null)!);
    }
}
