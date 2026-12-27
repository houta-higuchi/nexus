using Volo.Abp;
using Volo.Abp.Application.Services;

namespace Nexus.File.Recognition;

[RemoteService(false)]
public interface ITagProfileAppService : IApplicationService
{
    Task<TagProfileDto> GetAsync(Guid tagId, CancellationToken ct);
    Task<long> SaveAsync(Guid tagId, SaveTagProfileInput input, CancellationToken ct);
}
