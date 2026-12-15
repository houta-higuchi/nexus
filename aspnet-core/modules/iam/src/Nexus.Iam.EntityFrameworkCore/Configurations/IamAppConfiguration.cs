using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.Iam.Entities;

namespace Nexus.Iam.EntityFrameworkCore.Configurations;

public class IamAppConfiguration : IEntityTypeConfiguration<IamApp>
{
    public void Configure(EntityTypeBuilder<IamApp> builder)
    {
        builder.ToTable("iam_apps");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(128);
        builder.Property(x => x.Code).IsRequired().HasMaxLength(64);
        builder.Property(x => x.Url).IsRequired().HasMaxLength(512);
        builder.Property(x => x.Description).HasMaxLength(512);
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.UpdatedAt).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();
    }
}
