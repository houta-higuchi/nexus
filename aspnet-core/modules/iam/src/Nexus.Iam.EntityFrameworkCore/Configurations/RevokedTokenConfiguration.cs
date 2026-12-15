using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.Iam.Entities;

namespace Nexus.Iam.EntityFrameworkCore.Configurations;

public class RevokedTokenConfiguration : IEntityTypeConfiguration<RevokedToken>
{
    public void Configure(EntityTypeBuilder<RevokedToken> builder)
    {
        builder.ToTable("iam_revoked_tokens");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.JtiHash).IsRequired().HasMaxLength(128);
        builder.Property(x => x.UserId).IsRequired();
        builder.Property(x => x.ClientId).IsRequired().HasMaxLength(64);
        builder.Property(x => x.ExpiresAt).IsRequired();
        builder.Property(x => x.RevokedAt).IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.HasIndex(x => x.JtiHash).IsUnique();
        builder.HasIndex(x => x.ExpiresAt);
        builder.HasOne<IamUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
