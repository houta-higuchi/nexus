using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Recognition;
using Nexus.File.Tags;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Recognition;

[NexusConfiguration<FileDbContext>]
internal sealed class TagRecognitionProfileConfiguration : IEntityTypeConfiguration<TagRecognitionProfile>
{
    public TagRecognitionProfileConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<TagRecognitionProfile> builder)
    {
        builder.ToTable("TagRecognitionProfiles", table =>
            table.HasCheckConstraint("CK_TagRecognitionProfiles_Revision", "\"Revision\" > 0"));
        builder.ConfigureByConvention();
        builder.Property(p => p.Id).HasColumnName("TagId").ValueGeneratedNever();
        builder.HasOne<Tag>().WithOne().HasForeignKey<TagRecognitionProfile>(p => p.Id)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(p => p.Revision).IsConcurrencyToken();
        builder.Property(p => p.Definition).HasColumnType("jsonb").HasConversion(
            definition => JsonSerializer.Serialize(definition, (JsonSerializerOptions?)null),
            payload => JsonSerializer.Deserialize<TagRecognitionDefinition>(payload, (JsonSerializerOptions?)null)!);
    }
}
