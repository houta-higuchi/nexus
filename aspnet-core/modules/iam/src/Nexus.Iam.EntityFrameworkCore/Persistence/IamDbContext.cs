using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.OpenIddict.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.SettingManagement.EntityFrameworkCore;
using Volo.Abp.AuditLogging.EntityFrameworkCore;

namespace Nexus.Iam;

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
        var user = builder.Entity<IdentityUser>();
        const string live = "NOT \"IsDeleted\"";
        user.HasIndex(u => u.NormalizedUserName).IsUnique().HasFilter(live);
        user.HasIndex(u => u.NormalizedEmail).IsUnique().HasFilter(live);
        user.HasIndex(u => u.PhoneNumber).IsUnique().HasFilter(live);
        builder.ConfigureOpenIddict();
        builder.Entity<Volo.Abp.OpenIddict.Applications.OpenIddictApplication>()
            .HasIndex(c => c.ClientId).IsUnique();
        builder.ConfigurePermissionManagement();
        builder.ConfigureSettingManagement();
        builder.ConfigureAuditLogging();
        builder.Entity<UnifiedSession>().HasIndex(s => new { s.UserId, s.EndedAt });
        var application = builder.Entity<BusinessApplication>();
        application.HasKey(a => a.Code);
        application.Property(a => a.Name).IsConcurrencyToken();
        application.Property(a => a.Home).IsConcurrencyToken();
        application.Property(a => a.Icon).IsConcurrencyToken();
        application.Property(a => a.Enabled).IsConcurrencyToken();
    }
}

public sealed class DesignFactory : IDesignTimeDbContextFactory<IamDbContext>
{
    public DesignFactory()
    {
    }

    public IamDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<IamDbContext>().UseNpgsql().Options);
}
