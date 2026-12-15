using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Entities;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.Iam.EntityFrameworkCore;

public class IamDbContext : AbpDbContext<IamDbContext>
{
    public DbSet<IamUser> Users => Set<IamUser>();

    public DbSet<IamApp> Apps => Set<IamApp>();

    public DbSet<SsoSession> Sessions => Set<SsoSession>();

    public DbSet<AuthorizationCode> AuthorizationCodes => Set<AuthorizationCode>();

    public DbSet<RevokedToken> RevokedTokens => Set<RevokedToken>();

    public IamDbContext(DbContextOptions<IamDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(IamDbContext).Assembly);
    }
}
