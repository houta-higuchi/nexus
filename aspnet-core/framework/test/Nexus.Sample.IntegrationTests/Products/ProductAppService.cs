using System.Linq.Expressions;
using Nexus.Application.Services;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.ObjectMapping;
using Volo.Abp.Users;

namespace Nexus.Sample.IntegrationTests.Products;

[RemoteService(true)]
public class ProductAppService :
    NexusCrudAppService<Product, ProductDto, Guid, GetProductListInput, CreateProductInput, RenameProductInput>,
    IProductAppService
{
    private readonly IGuidGenerator _ids;
    private readonly ICurrentUser _user;

    public ProductAppService(IRepository<Product, Guid> products,
        IObjectMapper<NexusSampleIntegrationTestsModule> mapper, IGuidGenerator ids, ICurrentUser user)
        : base(products, mapper)
    {
        _ids = ids;
        _user = user;
    }

    protected override Task AuthorizeAsync(NexusOperation operation, CancellationToken cancellationToken)
    {
        var allowed = operation switch
        {
            NexusOperation.Get or NexusOperation.GetList => _user.IsAuthenticated,
            NexusOperation.Create or NexusOperation.Update or NexusOperation.Delete => _user.IsInRole("editor"),
            _ => false
        };
        if (!allowed) throw new AbpAuthorizationException();
        return Task.CompletedTask;
    }

    protected override Expression<Func<Product, ProductDto>> Projection() =>
        product => new ProductDto(product.Id, product.Name);

    protected override IQueryable<Product> Filter(IQueryable<Product> query, GetProductListInput input) =>
        query.WhereIf(!string.IsNullOrEmpty(input.Prefix), product => product.Name.StartsWith(input.Prefix!));

    protected override IOrderedQueryable<Product> Sort(IQueryable<Product> query, string? sorting) =>
        sorting == "Name desc" ? query.OrderByDescending(product => product.Name) : query.OrderBy(product => product.Name);

    protected override Task<Product> CreateEntityAsync(CreateProductInput input, CancellationToken cancellationToken) =>
        Task.FromResult(new Product(_ids.Create(), input.Name));

    protected override Task UpdateEntityAsync(Product entity, RenameProductInput input, CancellationToken cancellationToken)
    {
        entity.Rename(input.Name);
        return Task.CompletedTask;
    }
}
