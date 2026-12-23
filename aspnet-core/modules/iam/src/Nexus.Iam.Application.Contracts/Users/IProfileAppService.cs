using Volo.Abp;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Users;

[RemoteService(false)]
public interface IProfileAppService : IApplicationService
{
    Task<UserResult> SaveOwnAsync(Guid owner, ProfileEdit input, CancellationToken ct);
    Task<bool> ChangeOwnPasswordAsync(Guid owner, Guid sid, PasswordChange input, CancellationToken ct);
}
