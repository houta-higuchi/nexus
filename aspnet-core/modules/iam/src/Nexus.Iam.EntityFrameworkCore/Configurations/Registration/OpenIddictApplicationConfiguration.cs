using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Volo.Abp.OpenIddict.Applications;

namespace Nexus.Iam.EntityFrameworkCore.Registration;

[NexusConfiguration<IamDbContext>]
internal sealed class OpenIddictApplicationConfiguration : IEntityTypeConfiguration<OpenIddictApplication>
{
    public OpenIddictApplicationConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<OpenIddictApplication> builder)
    {
        builder.HasIndex(c => c.ClientId).IsUnique();
    }
}
