using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.Iam.Roles;
using Volo.Abp.Identity;

namespace Nexus.Iam.EntityFrameworkCore.Roles;

[NexusConfiguration<IamDbContext>]
internal sealed class AdminDelegationConfiguration : IEntityTypeConfiguration<AdminDelegation>
{
    public AdminDelegationConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<AdminDelegation> builder)
    {
        builder.HasKey(x => x.ManagerId);
        builder.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.ManagerId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.Property(x => x.StartsAt);
        builder.Property(x => x.EndsAt);
        builder.PrimitiveCollection(x => x.UserIds);
        builder.PrimitiveCollection(x => x.OrganizationIds);
        builder.PrimitiveCollection(x => x.RoleIds);
        builder.PrimitiveCollection(x => x.AssignableRoleIds);
        builder.PrimitiveCollection(x => x.Applications);
        builder.PrimitiveCollection(x => x.PolicyIds);
    }
}
