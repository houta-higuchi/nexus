using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Applications;
using Nexus.Iam.Sessions;
using Volo.Abp.AuditLogging.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.OpenIddict.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.SettingManagement.EntityFrameworkCore;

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
        builder.ConfigureIdentity();
        builder.ConfigureOpenIddict();
        builder.ConfigurePermissionManagement();
        builder.ConfigureSettingManagement();
        builder.ConfigureAuditLogging();
        builder.ConfigureIam();
    }
}
