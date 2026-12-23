using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Volo.Abp.OpenIddict.Applications;

namespace Nexus.Iam.EntityFrameworkCore.Registration;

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
