using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.Iam.Entities;

namespace Nexus.Iam.EntityFrameworkCore.Configurations;

public class IamUserConfiguration : IEntityTypeConfiguration<IamUser>
{
    public void Configure(EntityTypeBuilder<IamUser> builder)
    {
        builder.ToTable("iam_users");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Username).IsRequired().HasMaxLength(64);
        builder.Property(x => x.DisplayName).IsRequired().HasMaxLength(128);
        builder.Property(x => x.PasswordHash).IsRequired().HasMaxLength(512);
        builder.Property(x => x.Enabled).IsRequired();
        builder.Property(x => x.TokenVersion).IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.UpdatedAt).IsRequired();
        builder.HasIndex(x => x.Username).IsUnique();
    }
}
