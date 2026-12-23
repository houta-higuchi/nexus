using System.Linq.Expressions;
using Nexus.Application.Contracts.Pagination;
using Nexus.Application.Services;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Users;

namespace Nexus.Sample.IntegrationTests.Categories;

[RemoteService(true)]
public class CategoryAppService : NexusReadOnlyAppService<Category, CategoryDto, Guid, PageInput>, ICategoryAppService
{
    private readonly ICurrentUser _user;

    public CategoryAppService(IReadOnlyRepository<Category, Guid> categories, ICurrentUser user)
        : base(categories)
    {
        _user = user;
    }

    protected override Task AuthorizeAsync(NexusOperation operation, CancellationToken cancellationToken)
    {
        if (!_user.IsAuthenticated || operation is not (NexusOperation.Get or NexusOperation.GetList))
            throw new AbpAuthorizationException();
        return Task.CompletedTask;
    }

    protected override Expression<Func<Category, CategoryDto>> Projection() =>
        category => new CategoryDto(category.Id, category.Name);
}
