using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Volo.Abp.Identity;

namespace Nexus.Iam.EntityFrameworkCore.Users;

internal sealed class IdentityUserConfiguration : IEntityTypeConfiguration<IdentityUser>
{
    public IdentityUserConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<IdentityUser> builder)
    {
        const string live = "NOT \"IsDeleted\"";
        builder.HasIndex(u => u.NormalizedUserName).IsUnique().HasFilter(live);
        builder.HasIndex(u => u.NormalizedEmail).IsUnique().HasFilter(live);
        builder.HasIndex(u => u.PhoneNumber).IsUnique().HasFilter(live);
    }
}
