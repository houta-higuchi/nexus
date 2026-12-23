using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Applications;
using Nexus.Iam.Sessions;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.Iam.EntityFrameworkCore;

public class IamDbContext : AbpDbContext<IamDbContext>
{
    public IamDbContext(DbContextOptions<IamDbContext> options) : base(options)
    {
    }

    public DbSet<UnifiedSession> Sessions
    {
        get { return Set<UnifiedSession>(); }
    }

    public DbSet<BusinessApplication> Applications
    {
        get { return Set<BusinessApplication>(); }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ConfigureIam();
    }
}
