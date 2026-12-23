using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.Iam.Sessions;

namespace Nexus.Iam.EntityFrameworkCore.Sessions;

[NexusConfiguration<IamDbContext>]
internal sealed class UnifiedSessionConfiguration : IEntityTypeConfiguration<UnifiedSession>
{
    public UnifiedSessionConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<UnifiedSession> builder)
    {
        builder.HasIndex(s => new { s.UserId, s.EndedAt });
    }
}
