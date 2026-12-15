using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.Iam.Entities;

namespace Nexus.Iam.EntityFrameworkCore.Configurations;

public class AuthorizationCodeConfiguration : IEntityTypeConfiguration<AuthorizationCode>
{
    public void Configure(EntityTypeBuilder<AuthorizationCode> builder)
    {
        builder.ToTable("iam_authorization_codes");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.CodeHash).IsRequired().HasMaxLength(128);
        builder.Property(x => x.ClientId).IsRequired().HasMaxLength(64);
        builder.Property(x => x.UserId).IsRequired();
        builder.Property(x => x.SessionId).IsRequired();
        builder.Property(x => x.RedirectUri).IsRequired().HasMaxLength(512);
        builder.Property(x => x.CodeChallenge).IsRequired().HasMaxLength(128);
        builder.Property(x => x.CodeChallengeMethod).IsRequired().HasMaxLength(16);
        builder.Property(x => x.Scope).IsRequired().HasMaxLength(256);
        builder.Property(x => x.Nonce).HasMaxLength(512);
        builder.Property(x => x.ExpiresAt).IsRequired();
        builder.Property(x => x.ConsumedAt);
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.HasIndex(x => x.CodeHash).IsUnique();
        builder.HasIndex(x => x.ExpiresAt);
        builder.HasOne<IamUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<SsoSession>()
            .WithMany()
            .HasForeignKey(x => x.SessionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
