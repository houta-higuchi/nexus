using Nexus.Application.Mappings;
using Riok.Mapperly.Abstractions;

namespace Nexus.Sample.IntegrationTests.Products;

[Mapper(AutoUserMappings = false, RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public partial class ProductMapper : ReadOnlyMapper<Product, ProductDto>
{
    public ProductMapper()
    {
    }

    public override partial ProductDto Map(Product source);
}
