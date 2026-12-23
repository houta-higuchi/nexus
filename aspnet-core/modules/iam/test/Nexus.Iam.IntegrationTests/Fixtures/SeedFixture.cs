using Nexus.Iam.EntityFrameworkCore;
using OpenIddict.Abstractions;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal sealed class SeedFixture
{
    private readonly IdentityUserManager _users;
    private readonly IOpenIddictApplicationManager _clients;
    private readonly IPermissionDefinitionManager _definitions;
    private readonly IPermissionGrantRepository _grants;
    private readonly IDbContextProvider<IamDbContext> _contexts;

    public SeedFixture(
        IdentityUserManager users,
        IOpenIddictApplicationManager clients,
        IPermissionDefinitionManager definitions,
        IPermissionGrantRepository grants,
        IDbContextProvider<IamDbContext> contexts)
    {
        _users = users;
        _clients = clients;
        _definitions = definitions;
        _grants = grants;
        _contexts = contexts;
    }

    public IdentityUserManager Users
    {
        get { return _users; }
    }

    public IOpenIddictApplicationManager Clients
    {
        get { return _clients; }
    }

    public IPermissionDefinitionManager Definitions
    {
        get { return _definitions; }
    }

    public IPermissionGrantRepository Grants
    {
        get { return _grants; }
    }

    public IDbContextProvider<IamDbContext> Contexts
    {
        get { return _contexts; }
    }
}
