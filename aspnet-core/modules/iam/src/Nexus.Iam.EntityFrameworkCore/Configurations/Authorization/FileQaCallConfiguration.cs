using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.Iam.Authorization;

namespace Nexus.Iam.EntityFrameworkCore.Authorization;

[NexusConfiguration<IamDbContext>]
internal sealed class FileQaCallConfiguration : IEntityTypeConfiguration<FileQaCall>
{
    public FileQaCallConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<FileQaCall> builder)
    {
        builder.ToTable("FileQaCalls");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Chain);
        builder.Property(c => c.Used);
        builder.HasIndex(c => c.ExpiresAt);
    }
}
