using Nexus.Iam.Auditing;
using Nexus.Iam.EntityFrameworkCore;
using OpenIddict.Abstractions;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal sealed class AuditFixture
{
    private readonly IdentityUserManager _users;
    private readonly IIdentitySecurityLogRepository _logs;
    private readonly IdentitySecurityLogManager _logManager;
    private readonly IOpenIddictAuthorizationManager _authorizations;
    private readonly IDataFilter _filter;
    private readonly ISecurityHistoryAppService _history;
    private readonly ICurrentPrincipalAccessor _principals;
    private readonly IDbContextProvider<IamDbContext> _contexts;

    public AuditFixture(
        IdentityUserManager users,
        IIdentitySecurityLogRepository logs,
        IdentitySecurityLogManager logManager,
        IOpenIddictAuthorizationManager authorizations,
        IDataFilter filter,
        ISecurityHistoryAppService history,
        ICurrentPrincipalAccessor principals,
        IDbContextProvider<IamDbContext> contexts)
    {
        _users = users;
        _logs = logs;
        _logManager = logManager;
        _authorizations = authorizations;
        _filter = filter;
        _history = history;
        _principals = principals;
        _contexts = contexts;
    }

    public IdentityUserManager Users
    {
        get { return _users; }
    }

    public IIdentitySecurityLogRepository Logs
    {
        get { return _logs; }
    }

    public IdentitySecurityLogManager LogManager
    {
        get { return _logManager; }
    }

    public IOpenIddictAuthorizationManager Authorizations
    {
        get { return _authorizations; }
    }

    public IDataFilter Filter
    {
        get { return _filter; }
    }

    public ICurrentPrincipalAccessor Principals
    {
        get { return _principals; }
    }

    public ISecurityHistoryAppService History
    {
        get { return _history; }
    }

    public IDbContextProvider<IamDbContext> Contexts
    {
        get { return _contexts; }
    }
}
