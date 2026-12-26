using Volo.Abp.Application.Services;

namespace Nexus.File.FileReads;

public interface IRetirementAppService : IApplicationService
{
    Task<RetirementDto> RetirementAsync(RetirementInput input, CancellationToken ct);
}
