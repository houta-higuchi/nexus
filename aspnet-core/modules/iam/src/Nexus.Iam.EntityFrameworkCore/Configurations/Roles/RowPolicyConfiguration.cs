using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.Iam.Applications;
using Nexus.Iam.Roles;

namespace Nexus.Iam.EntityFrameworkCore.Roles;

[NexusConfiguration<IamDbContext>]
internal sealed class RowPolicyConfiguration : IEntityTypeConfiguration<RowPolicy>
{
    public RowPolicyConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<RowPolicy> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => new { x.Application, x.Name }).IsUnique();
        builder.Property(x => x.Condition).HasColumnType("jsonb");
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.HasOne<BusinessApplication>().WithMany().HasForeignKey(x => x.Application).OnDelete(DeleteBehavior.Restrict);
    }
}
