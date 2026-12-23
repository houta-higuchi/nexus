using Volo.Abp.Domain.Entities;

namespace Nexus.Sample.IntegrationTests.Categories;

public class Category : BasicAggregateRoot<Guid>
{
    private string _name;

    public Category(Guid id, string name) : base(id)
    {
        _name = name;
    }

    public string Name
    {
        get { return _name; }
        private set { _name = value; }
    }
}
