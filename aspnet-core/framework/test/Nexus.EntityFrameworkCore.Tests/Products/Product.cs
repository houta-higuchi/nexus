using Volo.Abp.Domain.Entities;

namespace Nexus.EntityFrameworkCore.Tests.Products;

public class Product : BasicAggregateRoot<Guid>
{
    private string _name;

    public Product(Guid id, string name) : base(id)
    {
        _name = name;
    }

    public string Name
    {
        get { return _name; }
        private set { _name = value; }
    }
}
