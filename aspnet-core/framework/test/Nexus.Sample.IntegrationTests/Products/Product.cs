using Volo.Abp.Domain.Entities.Auditing;

namespace Nexus.Sample.IntegrationTests.Products;

public class Product : FullAuditedAggregateRoot<Guid>
{
    private string _name = string.Empty;

    public Product(Guid id, string name) : base(id)
    {
        Rename(name);
    }

    public string Name
    {
        get { return _name; }
        private set { _name = value; }
    }

    public void Rename(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(name.Length, 80);
        Name = name.Trim();
    }
}
