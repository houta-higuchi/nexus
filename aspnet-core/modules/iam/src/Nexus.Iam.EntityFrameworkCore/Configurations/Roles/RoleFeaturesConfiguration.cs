using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.Iam.Applications;
using Nexus.Iam.Roles;
using Volo.Abp.Identity;

namespace Nexus.Iam.EntityFrameworkCore.Roles;

[NexusConfiguration<IamDbContext>]
internal sealed class RoleFeaturesConfiguration : IEntityTypeConfiguration<RoleFeatures>
{
    public RoleFeaturesConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<RoleFeatures> builder)
    {
        builder.HasKey(x => new { x.RoleId, x.Application });
        builder.Property(x => x.RoleName);
        builder.Property(x => x.Features);
        builder.Property(x => x.MachineSubjects);
        builder.Property(x => x.Ranges).HasColumnType("jsonb");
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.HasOne<IdentityRole>().WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<BusinessApplication>().WithMany().HasForeignKey(x => x.Application).OnDelete(DeleteBehavior.Restrict);
    }
}
