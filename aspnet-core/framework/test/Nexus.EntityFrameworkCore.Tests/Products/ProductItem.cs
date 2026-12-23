using Volo.Abp.Domain.Entities;

namespace Nexus.EntityFrameworkCore.Tests.Products;

public class ProductItem : Entity<Guid>
{
    public ProductItem(Guid id) : base(id)
    {
    }
}
