using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.Iam.Applications;
using Nexus.Iam.Machines;
using Nexus.Iam.Organizations;

namespace Nexus.Iam.EntityFrameworkCore.Machines;

[NexusConfiguration<IamDbContext>]
internal sealed class MachineIdentityConfiguration : IEntityTypeConfiguration<MachineIdentity>
{
    public MachineIdentityConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<MachineIdentity> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => x.ClientId).IsUnique();
        builder.Property(x => x.ClientId).HasMaxLength(100);
        builder.Property(x => x.Name).HasMaxLength(100);
        builder.Property(x => x.Kind).HasMaxLength(32);
        builder.Property(x => x.RoleIds);
        builder.Property(x => x.Enabled);
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BusinessApplication>().WithMany().HasForeignKey(x => x.Application).OnDelete(DeleteBehavior.Restrict);
    }
}
