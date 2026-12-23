using Nexus.Application.Contracts.Services;
using Volo.Abp.Application.Services;

namespace Nexus.Application.Tests.Labels;

public interface ILabelDirectoryAppService : IApplicationService,
    INexusReadOnlyAppService<LabelDto, Guid, LabelListInput>
{
}
