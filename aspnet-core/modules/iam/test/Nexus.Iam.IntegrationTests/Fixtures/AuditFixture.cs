using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.Auditing;
using Nexus.Iam.EntityFrameworkCore;
using OpenIddict.Abstractions;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;
using Volo.Abp.SecurityLog;
using Volo.Abp.Uow;
using Xunit;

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

    internal static async Task VerifyRetentionAsync(WebApplication app, int days)
    {
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var audit = ActivatorUtilities.CreateInstance<AuditFixture>(services);
        var units = services.GetRequiredService<IUnitOfWorkManager>();
        var guids = services.GetRequiredService<IGuidGenerator>();

        // 将清理时点推到未来，避免启动时的后台清理提前删掉测试记录。
        var sweep = DateTime.UtcNow.AddDays(days + 1);
        var request = Guid.NewGuid().ToString("N");
        IdentitySecurityLog Entry(int age) => new IdentitySecurityLog(guids, new SecurityLogInfo
        {
            Identity = "Nexus", Action = "Success", CreationTime = sweep.AddDays(-age), CorrelationId = request
        });

        var recent = Entry(days - 1);
        var expired = Entry(days + 1);
        Guid admin;
        using (var unit = units.Begin())
        {
            admin = (await audit.Users.FindByNameAsync("admin"))!.Id;
            await audit.Logs.InsertManyAsync([recent, expired]);
            await unit.CompleteAsync();
        }

        using var actor = audit.Principals.Change(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(AbpClaimTypes.UserId, admin.ToString())], "Test")));
        Assert.Equal(2, (await audit.History.ListAsync(request, 1, default)).Count);
        using (var unit = units.Begin())
        {
            await audit.History.PurgeAsync(sweep, default);
            await unit.CompleteAsync();
        }
        Assert.Equal(recent.Id, Assert.Single(await audit.History.ListAsync(request, 1, default)).Id);
    }
}
