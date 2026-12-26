using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.VersionGrants;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.VersionGrants;

[NexusConfiguration<FileDbContext>]
internal sealed class VersionGrantConfiguration : IEntityTypeConfiguration<VersionGrant>
{
    public VersionGrantConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<VersionGrant> builder)
    {
        builder.ToTable("VersionGrants");
        builder.ConfigureByConvention();
        builder.Property(g => g.Purpose).HasMaxLength(16);
        builder.Property(g => g.Principal).HasMaxLength(16);
        builder.Property(g => g.VersionScope).HasMaxLength(16);
        builder.Property(g => g.RevokedAt).IsConcurrencyToken();
        builder.HasIndex(g => new { g.FileId, g.VersionScope, g.VersionId, g.Principal, g.RoleId, g.OrganizationId, g.Purpose })
            .IsUnique().AreNullsDistinct(false).HasFilter("\"RevokedAt\" IS NULL");
    }
}
