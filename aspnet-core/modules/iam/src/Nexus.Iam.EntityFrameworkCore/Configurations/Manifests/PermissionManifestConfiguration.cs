using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.Iam.Applications;
using Nexus.Iam.Manifests;

namespace Nexus.Iam.EntityFrameworkCore.Manifests;

[NexusConfiguration<IamDbContext>]
internal sealed class PermissionManifestConfiguration : IEntityTypeConfiguration<PermissionManifest>
{
    public PermissionManifestConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<PermissionManifest> builder)
    {
        builder.HasKey(x => new { x.Application, x.Revision });
        builder.HasIndex(x => new { x.Application, x.Module, x.ModuleVersion }).IsUnique().HasFilter("\"Administrative\" = FALSE");
        builder.Property(x => x.Administrative);
        builder.Property(x => x.Retired);
        builder.Property(x => x.Overrides).HasColumnType("jsonb");
        builder.Property(x => x.Content).HasColumnType("jsonb");
        builder.HasOne<BusinessApplication>().WithMany().HasForeignKey(x => x.Application)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
