using Volo.Abp;
using Volo.Abp.Application.Services;

namespace Nexus.Iam;

public sealed class SessionIdentityDto
{
    private readonly Guid _userId;
    private readonly Guid _sessionId;
    private readonly string? _name;

    public SessionIdentityDto(Guid userId, Guid sessionId, string? name)
    {
        _userId = userId;
        _sessionId = sessionId;
        _name = name;
    }

    public Guid UserId
    {
        get { return _userId; }
    }

    public Guid SessionId
    {
        get { return _sessionId; }
    }

    public string? Name
    {
        get { return _name; }
    }
}

[RemoteService(false)]
public interface ISessionLifecycleAppService : IApplicationService
{
    Task<Guid> CreateAsync(Guid userId, string? device = null);
    Task<PageResult<DeviceSummary>> OnlineAsync(Guid? owner, Guid? current, int page, CancellationToken ct);
    Task<bool> ValidateAsync(SessionIdentityDto? identity, bool activity, CancellationToken ct);
    Task<Guid?> LogoutAsync(SessionIdentityDto? identity, string application, CancellationToken ct);
    Task<bool> EndDeviceAsync(Guid owner, Guid id, Guid current, CancellationToken ct);
}
