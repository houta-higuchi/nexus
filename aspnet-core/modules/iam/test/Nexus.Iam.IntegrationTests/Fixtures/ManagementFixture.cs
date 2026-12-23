using Nexus.Iam.Registration;
using Nexus.Iam.Roles;
using Nexus.Iam.Users;
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal sealed class ManagementFixture
{
    private readonly IdentityUserManager _users;
    private readonly IUserAppService _userService;
    private readonly IRoleAppService _roleService;
    private readonly IRegistrationAppService _registrationService;
    private readonly ICurrentPrincipalAccessor _principals;

    public ManagementFixture(
        IdentityUserManager users,
        IUserAppService userService,
        IRoleAppService roleService,
        IRegistrationAppService registrationService,
        ICurrentPrincipalAccessor principals)
    {
        _users = users;
        _userService = userService;
        _roleService = roleService;
        _registrationService = registrationService;
        _principals = principals;
    }

    public IdentityUserManager Users
    {
        get { return _users; }
    }

    public IUserAppService UserService
    {
        get { return _userService; }
    }

    public IRoleAppService RoleService
    {
        get { return _roleService; }
    }

    public IRegistrationAppService RegistrationService
    {
        get { return _registrationService; }
    }

    public ICurrentPrincipalAccessor Principals
    {
        get { return _principals; }
    }
}
