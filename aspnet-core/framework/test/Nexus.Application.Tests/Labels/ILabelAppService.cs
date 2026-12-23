using Nexus.Application.Contracts.Services;
using Volo.Abp.Application.Services;

namespace Nexus.Application.Tests.Labels;

public interface ILabelAppService : IApplicationService,
    INexusCrudAppService<LabelDto, Guid, LabelListInput, CreateLabelInput, RenameLabelInput>
{
}
