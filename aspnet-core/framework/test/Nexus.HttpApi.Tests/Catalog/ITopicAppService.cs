using Nexus.Application.Contracts.Pagination;
using Nexus.Application.Contracts.Services;
using Volo.Abp.Application.Services;

namespace Nexus.HttpApi.Tests.Catalog;

public interface ITopicAppService : IApplicationService, INexusReadOnlyAppService<TopicDto, int, PageInput>
{
}
