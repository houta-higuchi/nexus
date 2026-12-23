using Microsoft.Extensions.Options;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.SecurityLog;
using Volo.Abp.Users;

namespace Nexus.Iam.Auditing;

[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(ISecurityLogStore))]
public sealed class AdminSecurityLogStore : ISecurityLogStore, ITransientDependency
{
    private readonly IdentitySecurityLogStore _independent;
    private readonly IIdentitySecurityLogRepository _logs;
    private readonly IGuidGenerator _ids;
    private readonly ICurrentUser _actor;
    private readonly AbpSecurityLogOptions _options;

    public AdminSecurityLogStore(
        IdentitySecurityLogStore independent,
        IIdentitySecurityLogRepository logs,
        IGuidGenerator ids,
        ICurrentUser actor,
        IOptions<AbpSecurityLogOptions> options)
    {
        _independent = independent;
        _logs = logs;
        _ids = ids;
        _actor = actor;
        _options = options.Value;
    }

    public Task SaveAsync(SecurityLogInfo info)
    {
        var kind = AdminSecurityLogContext.TakeEventKind(info);
        if (kind == AdminSecurityLogContext.EventKind.Ordinary)
            return _independent.SaveAsync(info);

        if (!_options.IsEnabled) return Task.CompletedTask;
        info.UserId = _actor.Id;
        info.UserName ??= _actor.UserName;
        // IdentitySecurityLogStore starts a separate unit of work. Only denials must survive rollback.
        return kind == AdminSecurityLogContext.EventKind.Denial
            ? _independent.SaveAsync(info)
            : _logs.InsertAsync(new IdentitySecurityLog(_ids, info));
    }
}
