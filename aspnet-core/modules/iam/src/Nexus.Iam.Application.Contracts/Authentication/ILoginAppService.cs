using Nexus.Iam.Registration;
using Volo.Abp;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Authentication;

[RemoteService(false)]
public interface ILoginAppService : IApplicationService
{
    Task<LoginResultDto> LoginAsync(LoginInput input, CancellationToken ct);
    Task<ApplicationInput?> ResolveAsync(string id, string callback, CancellationToken ct);
    Task<bool> ClientEnabledAsync(string? id, string application, CancellationToken ct);
    Task<AuthorizedUserDto?> FindAuthorizedAsync(string subject, string? code, CancellationToken ct, bool clientEnabled = true);
}
