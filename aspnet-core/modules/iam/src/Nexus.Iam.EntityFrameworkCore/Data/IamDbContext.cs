using Microsoft.EntityFrameworkCore;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.Iam.Applications;
using Nexus.Iam.Manifests;
using Nexus.Iam.Machines;
using Nexus.Iam.Organizations;
using Nexus.Iam.Roles;
using Nexus.Iam.Sessions;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.Iam.EntityFrameworkCore;

public class IamDbContext : AbpDbContext<IamDbContext>
{
    public IamDbContext(DbContextOptions<IamDbContext> options) : base(options)
    {
    }

    public DbSet<MachineIdentity> Machines
    {
        get { return Set<MachineIdentity>(); }
    }

    public DbSet<AdminDelegation> AdminDelegations
    {
        get { return Set<AdminDelegation>(); }
    }

    public DbSet<MandatoryPolicy> MandatoryPolicies
    {
        get { return Set<MandatoryPolicy>(); }
    }

    public DbSet<RowPolicy> RowPolicies
    {
        get { return Set<RowPolicy>(); }
    }

    public DbSet<RoleFeatures> RoleFeatures
    {
        get { return Set<RoleFeatures>(); }
    }

    public DbSet<ScopedRoleAssignment> ScopedRoleAssignments
    {
        get { return Set<ScopedRoleAssignment>(); }
    }

    public DbSet<UserMembership> UserMemberships
    {
        get { return Set<UserMembership>(); }
    }

    public DbSet<Position> Positions
    {
        get { return Set<Position>(); }
    }

    public DbSet<Organization> Organizations
    {
        get { return Set<Organization>(); }
    }

    public DbSet<UnifiedSession> Sessions
    {
        get { return Set<UnifiedSession>(); }
    }

    public DbSet<BusinessApplication> Applications
    {
        get { return Set<BusinessApplication>(); }
    }

    public DbSet<PermissionManifest> PermissionManifests
    {
        get { return Set<PermissionManifest>(); }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        // ABP installs query filters only on entities already in the model.
        builder.ConfigureIamModules();
        base.OnModelCreating(builder);
        builder.ApplyNexusConfigurations<IamDbContext>();
    }
}
