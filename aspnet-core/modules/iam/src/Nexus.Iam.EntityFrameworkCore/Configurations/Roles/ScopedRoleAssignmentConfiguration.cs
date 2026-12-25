using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.Iam.Organizations;
using Nexus.Iam.Roles;
using Volo.Abp.Identity;

namespace Nexus.Iam.EntityFrameworkCore.Roles;

[NexusConfiguration<IamDbContext>]
internal sealed class ScopedRoleAssignmentConfiguration : IEntityTypeConfiguration<ScopedRoleAssignment>
{
    public ScopedRoleAssignmentConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<ScopedRoleAssignment> builder)
    {
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Reason).HasMaxLength(200);
        builder.Property(a => a.GrantedAt);
        builder.Property(a => a.GrantedBy);
        builder.Property(a => a.StartsAt);
        builder.Property(a => a.EndsAt);
        builder.ToTable(table => table.HasCheckConstraint("CK_ScopedRole_Window", """
            ("StartsAt" IS NULL AND "EndsAt" IS NULL)
            OR ("StartsAt" IS NOT NULL AND "EndsAt" IS NOT NULL AND "StartsAt" < "EndsAt")
            """));
        builder.Property(a => a.RevokedAt).IsConcurrencyToken();
        builder.Property(a => a.RevokedBy);
        builder.HasOne<UserMembership>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Organization>().WithMany().HasForeignKey(a => a.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<IdentityRole>().WithMany().HasForeignKey(a => a.RoleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => new { a.UserId, a.OrganizationId, a.RoleId })
            .IsUnique().HasFilter("\"RevokedAt\" IS NULL AND \"EndsAt\" IS NULL");
    }
}
