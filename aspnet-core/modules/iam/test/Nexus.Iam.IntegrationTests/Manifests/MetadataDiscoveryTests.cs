using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Contracts.Authorization;
using Nexus.Domain.Shared.Authorization;
using Nexus.HttpApi.Authorization;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Manifests;

public sealed class MetadataDiscoveryTests
{
    public MetadataDiscoveryTests()
    {
    }

    [PermissionResource("Product", "商品", "controlled")]
    private sealed class Product
    {
        private string _name = "";

        public Product()
        {
        }

        [PermissionField("name", "ordinary")]
        public string Name
        {
            get { return _name; }
            set { _name = value; }
        }
    }

    internal static WebApplication Shop()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddControllers().ConfigureApplicationPartManager(parts => parts.ApplicationParts.Clear())
            .AddApplicationPart(typeof(GoodsController).Assembly);
        var app = builder.Build();
        app.MapControllers();
        return app;
    }

    internal static JsonElement Discover(WebApplication app, Action<ModelBuilder>? configure = null)
    {
        var model = new ModelBuilder();
        model.Entity<Product>().Property(p => p.Name);
        configure?.Invoke(model);
        var mappings = model.Model.GetEntityTypes().Select(entity =>
            (entity.ClrType, entity.GetProperties().Select(property => property.Name)));
        return PermissionManifest.Discover(app, "/api/app", "1.0.0", "0",
            new Dictionary<string, string> { ["Product.View"] = "查看商品" }, mappings);
    }

    [Fact]
    public async Task Contract_and_mapped_properties_produce_the_external_module_manifest()
    {
        await using var app = Shop();
        var expected = await System.IO.File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "TestData", "product-manifest.json"));
        Assert.True(JsonElement.DeepEquals(JsonSerializer.Deserialize<JsonElement>(expected), Discover(app)));
    }

    private sealed class Unclassified
    {
        public Unclassified()
        {
        }
    }

    [Theory]
    [InlineData("missing-property")]
    [InlineData("missing-entity")]
    [InlineData("unclassified")]
    public async Task Incomplete_persistence_mappings_block_the_entire_module(string omission)
    {
        await using var app = Shop();
        Assert.Throws<InvalidOperationException>(() => Discover(app, model =>
        {
            if (omission == "missing-property") model.Entity<Product>().Ignore(p => p.Name);
            if (omission == "missing-entity") model.Ignore<Product>();
            if (omission == "unclassified") model.Entity<Unclassified>();
        }));
    }

    [Theory]
    [InlineData("typed", true)]
    [InlineData("missing-endpoint")]
    [InlineData("missing-purpose")]
    [InlineData("missing-ceiling")]
    [InlineData("unknown-field")]
    [InlineData("duplicate-operation")]
    [InlineData("duplicate-api")]
    [InlineData("blank-code")]
    [InlineData("missing-use")]
    [InlineData("missing-feature")]
    [InlineData("wrong-contributor")]
    [InlineData("missing-type")]
    [InlineData("wrong-type")]
    [InlineData("unsupported-constraint")]
    public async Task Every_module_endpoint_requires_an_unambiguous_typed_operation(string variant, bool valid = false)
    {
        await using var app = Shop();
        var route = variant switch
        {
            "missing-type" => "{id}",
            "wrong-type" => "{id:int}",
            "unsupported-constraint" => "{id:alpha}",
            _ => "{id:guid}"
        };
        var endpoint = app.MapGet("/api/app/product/" + route, (Guid id) => id);
        if (variant != "missing-endpoint")
        {
            var code = variant == "blank-code" ? " " : variant == "duplicate-api" ? "Product.GetList" : "Product.Get";
            var operation = variant == "duplicate-operation" ? "Product.List" : "Product.Detail";
            endpoint.WithMetadata(new PermissionApiAttribute(code, "商品详情", operation),
                new OperationPermissionAttribute(variant == "missing-feature" ? "Unknown" : "Product.View"));
            if (variant != "missing-use")
                endpoint.WithMetadata(new ResourceUseAttribute("Product", "Read",
                    variant == "missing-purpose" ? "" : "Detail",
                    variant == "missing-ceiling" ? null! : [variant == "unknown-field" ? "cost" : "name"],
                    variant == "wrong-contributor" ? "Unknown" : "Product.View"));
        }

        if (!valid)
        {
            Assert.Throws<InvalidOperationException>(() => Discover(app));
            return;
        }
        var api = Assert.Single(Discover(app).GetProperty("apis").EnumerateArray(),
            value => value.GetProperty("code").GetString() == "Product.Get");
        var actual = Assert.Single(api.GetProperty("routes").EnumerateArray());
        Assert.Equal("GET", actual.GetProperty("method").GetString());
        Assert.Equal("/api/app/product/{id}", actual.GetProperty("path").GetString());
        Assert.Equal("uuid", actual.GetProperty("parameterTypes").GetProperty("id").GetString());
    }

    [PermissionResource("Batch", "批次", "inherited", "Product", ForeignKey = nameof(Batch.ProductName), ParentKey = nameof(Product.Name))]
    private sealed class Batch
    {
        private string _productName = "";
        public string ProductName
        {
            get { return _productName; }
            set { _productName = value; }
        }

        private Guid _owner;
        private decimal? _cost;

        public Batch()
        {
        }

        [PermissionField("owner", "controlled")]
        public Guid Owner
        {
            get { return _owner; }
            set { _owner = value; }
        }

        [PermissionField("cost", "sensitive")]
        public decimal? Cost
        {
            get { return _cost; }
            set { _cost = value; }
        }
    }

    [PermissionResource("Cycle", "循环", "inherited", "Cycle")]
    private sealed class Cycle
    {
        public Cycle()
        {
        }
    }

    [Fact]
    public async Task Inheritance_without_a_mapped_parent_key_blocks_discovery()
    {
        await using var app = Shop();
        Assert.Throws<InvalidOperationException>(() => Discover(app, model =>
        {
            model.Entity<Batch>().Property(p => p.Owner);
            model.Entity<Batch>().Property(p => p.Cost);
        }));
    }

    [Theory]
    [InlineData("mapped")]
    [InlineData("cycle")]
    [InlineData("missing-parent")]
    [InlineData("unknown-write-field")]
    public async Task Inherited_resources_only_expose_the_declared_capabilities_of_mapped_fields(string variant)
    {
        await using var app = Shop();
        app.MapPut("/api/app/batch", () => "ok").WithMetadata(
            new PermissionApiAttribute("Batch.Update", "更新批次", "Batch.Edit"),
            new OperationPermissionAttribute("Product.View"),
            new ResourceUseAttribute("Batch", "Update", "Edit", [], "Product.View")
            {
                WriteFields = [variant == "unknown-write-field" ? "absent" : "cost"]
            });
        JsonElement Build() => Discover(app, model =>
        {
            model.Entity<Batch>().Property(p => p.Owner);
            model.Entity<Batch>().Property(p => p.Cost);
            model.Entity<Batch>().Property(p => p.ProductName);
            if (variant == "cycle") model.Entity<Cycle>();
            if (variant == "missing-parent") model.Ignore<Product>();
        });
        if (variant != "mapped")
        {
            Assert.Throws<InvalidOperationException>(() => Build());
            return;
        }
        var manifest = Build();
        var batch = Assert.Single(manifest.GetProperty("resources").EnumerateArray(),
            value => value.GetProperty("code").GetString() == "Batch");
        Assert.Equal("Product", batch.GetProperty("parent").GetString());
        var fields = batch.GetProperty("fields").EnumerateArray()
            .ToDictionary(f => f.GetProperty("code").GetString()!, f => f.GetProperty("type").GetString());
        Assert.Equal("decimal", fields["cost"]);
        Assert.Equal("id", fields["owner"]);
        var update = Assert.Single(manifest.GetProperty("apis").EnumerateArray(),
            value => value.GetProperty("code").GetString() == "Batch.Update");
        var ceiling = Assert.Single(update.GetProperty("uses").EnumerateArray()).GetProperty("fieldCeiling");
        var field = Assert.Single(ceiling.EnumerateObject());
        Assert.Equal("cost", field.Name);
        Assert.Equal("hidden", field.Value.GetProperty("read").GetString());
        Assert.Equal("write", Assert.Single(field.Value.GetProperty("permissions").EnumerateArray()).GetString());
    }
}
