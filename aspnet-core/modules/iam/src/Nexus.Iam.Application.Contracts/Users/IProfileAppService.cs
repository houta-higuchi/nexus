using Volo.Abp;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Users;

[RemoteService(false)]
public interface IProfileAppService : IApplicationService
{
    Task<UserResult> SaveOwnAsync(Guid owner, UpdateProfileInput input, CancellationToken ct);
    Task<bool> ChangeOwnPasswordAsync(Guid owner, Guid sid, ChangeOwnPasswordInput input, CancellationToken ct);
}
