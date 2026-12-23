using Nexus.Application.Contracts.Pagination;
using Nexus.Application.Contracts.Services;
using Volo.Abp.Application.Services;

namespace Nexus.Sample.IntegrationTests.Categories;

public interface ICategoryAppService : IApplicationService, INexusReadOnlyAppService<CategoryDto, Guid, PageInput>
{
}
