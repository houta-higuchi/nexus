using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.Iam.Organizations;

namespace Nexus.Iam.EntityFrameworkCore.Organizations;

[NexusConfiguration<IamDbContext>]
internal sealed class OrganizationConfiguration : IEntityTypeConfiguration<Organization>
{
    public OrganizationConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<Organization> builder)
    {
        builder.HasKey(node => node.Id);
        builder.Property(node => node.Name).HasMaxLength(100);
        builder.Property(node => node.Kind).HasMaxLength(32);
        builder.Property(node => node.Version).IsConcurrencyToken();
        builder.HasOne<Organization>().WithMany().HasForeignKey(node => node.ParentId).OnDelete(DeleteBehavior.Restrict);
    }
}
