using Nexus.Iam.EntityFrameworkCore;
using Nexus.Iam.Sessions;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Security.Claims;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal sealed class IdentityFixture
{
    private readonly ICurrentPrincipalAccessor _principals;
    private readonly IdentityUserManager _users;
    private readonly IdentityRoleManager _roles;
    private readonly IPermissionDataSeeder _permissions;
    private readonly ISessionLifecycleAppService _sessions;
    private readonly IDbContextProvider<IamDbContext> _contexts;

    public IdentityFixture(
        ICurrentPrincipalAccessor principals,
        IdentityUserManager users,
        IdentityRoleManager roles,
        IPermissionDataSeeder permissions,
        ISessionLifecycleAppService sessions,
        IDbContextProvider<IamDbContext> contexts)
    {
        _principals = principals;
        _users = users;
        _roles = roles;
        _permissions = permissions;
        _sessions = sessions;
        _contexts = contexts;
    }

    public ICurrentPrincipalAccessor Principals
    {
        get { return _principals; }
    }

    public IdentityUserManager Users
    {
        get { return _users; }
    }

    public IdentityRoleManager Roles
    {
        get { return _roles; }
    }

    public IPermissionDataSeeder Permissions
    {
        get { return _permissions; }
    }

    public ISessionLifecycleAppService Sessions
    {
        get { return _sessions; }
    }

    public IDbContextProvider<IamDbContext> Contexts
    {
        get { return _contexts; }
    }
}
