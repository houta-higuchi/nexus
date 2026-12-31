using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.Iam.Organizations;
using Volo.Abp.Identity;

namespace Nexus.Iam.EntityFrameworkCore.Organizations;

[NexusConfiguration<IamDbContext>]
internal sealed class UserMembershipConfiguration : IEntityTypeConfiguration<UserMembership>
{
    public UserMembershipConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<UserMembership> builder)
    {
        builder.HasKey(member => member.UserId);
        builder.Property(member => member.Version).IsConcurrencyToken();
        builder.Property(member => member.PrimaryId);
        builder.PrimitiveCollection(member => member.OrganizationIds);
        builder.PrimitiveCollection(member => member.PositionIds);
        builder.HasIndex(member => member.PositionIds).HasMethod("gin");
        builder.HasIndex(member => member.OrganizationIds).HasMethod("gin");
        builder.HasOne<IdentityUser>().WithMany().HasForeignKey(member => member.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Organization>().WithMany().HasForeignKey(member => member.PrimaryId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(table => table.HasCheckConstraint("CK_Membership_Primary", """
            (cardinality("OrganizationIds") = 0 AND "PrimaryId" IS NULL)
            OR ("PrimaryId" IS NOT NULL AND "PrimaryId" = ANY("OrganizationIds"))
            """));
    }
}
