using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.Iam.Applications;
using Nexus.Iam.Roles;

namespace Nexus.Iam.EntityFrameworkCore.Roles;

[NexusConfiguration<IamDbContext>]
internal sealed class MandatoryPolicyConfiguration : IEntityTypeConfiguration<MandatoryPolicy>
{
    public MandatoryPolicyConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<MandatoryPolicy> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Executor);
        builder.Property(x => x.CompanyId);
        builder.Property(x => x.MaximumLevel);
        builder.HasIndex(x => new { x.Application, x.Module, x.Resource }).IsUnique();
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.HasOne<BusinessApplication>().WithMany().HasForeignKey(x => x.Application).OnDelete(DeleteBehavior.Restrict);
    }
}
