using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Values;
using Xunit;

namespace Nexus.Domain.Tests.Products;

public sealed class ProductTests
{
    public ProductTests()
    {
    }

    [Fact]
    public void A_product_keeps_its_identity_and_accepts_only_valid_names()
    {
        var id = Guid.NewGuid();
        var product = new Product(id, "Desk");
        Assert.True(product.EntityEquals(new Product(id, "Chair")));
        Assert.Equal(new ProductName("Desk"), product.Name);
        Assert.NotEqual(new ProductName("Chair"), product.Name);
        Assert.Throws<ArgumentException>(() => product.Rename(" "));
        Assert.Equal(new ProductName("Desk"), product.Name);
        product.Rename("Chair");
        Assert.Equal(new ProductName("Chair"), product.Name);
    }

    private sealed class Product : BasicAggregateRoot<Guid>
    {
        private ProductName name;

        public Product(Guid id, string name) : base(id)
        {
            this.name = new ProductName(name);
        }

        public ProductName Name
        {
            get { return name; }
        }

        public void Rename(string value)
        {
            name = new ProductName(value);
        }
    }

    private sealed class ProductName : ValueObject
    {
        private readonly string value;

        public ProductName(string value)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            this.value = value;
        }

        public override bool Equals(object? other) => other != null && ValueEquals(other);

        public override int GetHashCode() => value.GetHashCode();

        protected override IEnumerable<object> GetAtomicValues()
        {
            yield return value;
        }
    }
}
