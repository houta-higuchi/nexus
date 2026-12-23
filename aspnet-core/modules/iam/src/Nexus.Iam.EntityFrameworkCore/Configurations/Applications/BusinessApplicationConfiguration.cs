using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.Iam.Applications;

namespace Nexus.Iam.EntityFrameworkCore.Applications;

[NexusConfiguration<IamDbContext>]
internal sealed class BusinessApplicationConfiguration : IEntityTypeConfiguration<BusinessApplication>
{
    public BusinessApplicationConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<BusinessApplication> builder)
    {
        builder.HasKey(a => a.Code);
        builder.Property(a => a.Name).IsConcurrencyToken();
        builder.Property(a => a.Home).IsConcurrencyToken();
        builder.Property(a => a.Icon).IsConcurrencyToken();
        builder.Property(a => a.Enabled).IsConcurrencyToken();
    }
}
