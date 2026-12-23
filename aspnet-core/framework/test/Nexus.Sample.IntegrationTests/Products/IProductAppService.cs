using Nexus.Application.Contracts.Services;
using Volo.Abp.Application.Services;

namespace Nexus.Sample.IntegrationTests.Products;

public interface IProductAppService : IApplicationService,
    INexusCrudAppService<ProductDto, Guid, GetProductListInput, CreateProductInput, RenameProductInput>
{
}
