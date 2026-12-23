using Nexus.Iam.Authorization;
using Nexus.Iam.Pagination;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Identity;

namespace Nexus.Iam.Sessions;

[RemoteService(false)]
public class SessionLifecycleAppService : ApplicationService, ISessionLifecycleAppService
{
    private readonly SessionManager manager;
    private readonly ISessionRepository repository;
    private readonly TimeProvider time;
    private readonly IAdminOperationAccess authorization;
    private readonly Volo.Abp.Users.ICurrentUser actor;
    private readonly IdentitySecurityLogManager audit;

    public SessionLifecycleAppService(
        SessionManager manager,
        ISessionRepository repository,
        TimeProvider time,
        IAdminOperationAccess authorization,
        Volo.Abp.Users.ICurrentUser actor,
        IdentitySecurityLogManager audit)
    {
        this.manager = manager;
        this.repository = repository;
        this.time = time;
        this.authorization = authorization;
        this.actor = actor;
        this.audit = audit;
    }

    public virtual Task<Guid> CreateAsync(Guid userId, string? device = null)
    {
        return manager.CreateAsync(userId, device);
    }

    public virtual async Task<PageResultDto<DeviceSummaryDto>> OnlineAsync(Guid? owner, Guid? current, int page, CancellationToken ct)
    {
        if (owner == null) await authorization.RequireOperationAsync<ISessionAppService>(ct, operation: nameof(ISessionAppService.GetListAsync));
        else authorization.RequireOwner(owner);
        var now = time.GetUtcNow();
        var (total, rows) = await repository.OnlineAsync(owner, current, page, now, ct);
        return new(total, rows.Select(r => new DeviceSummaryDto(r.Id, r.UserName,
            r.Device ?? "未知设备", r.Current, r.CreatedAt, r.LastActivityAt)).ToArray());
    }

    public virtual async Task<bool> ValidateAsync(SessionIdentityInput? identity, bool activity, CancellationToken ct)
    {
        if (identity == null) return false;
        var state = await manager.ValidateAsync(identity.UserId, identity.SessionId, activity, ct);
        if (state == SessionState.Expired)
            await audit.SaveAsync(new IdentitySecurityLogContext
            {
                Identity = "Nexus", Action = "SessionExpired", UserName = identity.Name ?? identity.UserId.ToString()
            });
        return state == SessionState.Active;
    }

    public virtual async Task<Guid?> LogoutAsync(SessionIdentityInput? identity, string application, CancellationToken ct)
    {
        if (identity == null || !await ValidateAsync(identity, false, ct)) return null;
        if (!await manager.EndAsync(identity.UserId, identity.SessionId, null, ct)) return null;
        await audit.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = "Nexus", Action = "Logout", ClientId = application,
            UserName = identity.Name ?? identity.UserId.ToString()
        });
        return identity.SessionId;
    }

    public virtual async Task<bool> EndDeviceAsync(Guid owner, Guid id, Guid current, CancellationToken ct)
    {
        if (actor.Id != owner || !await manager.EndAsync(owner, id, current, ct)) return false;
        await audit.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = "Nexus", Action = "DeviceLogout", UserName = actor.UserName, ClientId = "SSO"
        });
        return true;
    }
}
