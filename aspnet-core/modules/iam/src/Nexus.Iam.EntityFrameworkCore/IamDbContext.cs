using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.OpenIddict.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.SettingManagement.EntityFrameworkCore;
using Volo.Abp.AuditLogging.EntityFrameworkCore;

namespace Nexus.Iam;

public class IamDbContext(DbContextOptions<IamDbContext> options) : AbpDbContext<IamDbContext>(options)
{
    public DbSet<UnifiedSession> Sessions => Set<UnifiedSession>();
    public DbSet<BusinessApplication> Applications => Set<BusinessApplication>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ConfigureIdentity();
        builder.ConfigureOpenIddict();
        builder.ConfigurePermissionManagement();
        builder.ConfigureSettingManagement();
        builder.ConfigureAuditLogging();
        builder.Entity<UnifiedSession>().HasIndex(s => new { s.UserId, s.EndedAt });
        builder.Entity<BusinessApplication>().HasKey(a => a.Code);
    }
}

public sealed record BusinessApplication(string Code, string Name, string Home, bool Enabled);

public sealed class DesignFactory : IDesignTimeDbContextFactory<IamDbContext>
{
    public IamDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<IamDbContext>().UseNpgsql().Options);
}
