using System.Linq.Expressions;
using Nexus.Application.Services;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;

namespace Nexus.Application.Tests.Labels;

public class LabelDirectoryAppService :
    NexusReadOnlyAppService<Label, LabelDto, Guid, LabelListInput>, ILabelDirectoryAppService
{
    private readonly HashSet<NexusOperation> _permissions;

    public LabelDirectoryAppService(IReadOnlyRepository<Label, Guid> repository,
        HashSet<NexusOperation> permissions) : base(repository)
    {
        _permissions = permissions;
    }

    protected override Task AuthorizeAsync(NexusOperation operation, CancellationToken cancellationToken)
    {
        if (!_permissions.Contains(operation)) throw new AbpAuthorizationException();
        return Task.CompletedTask;
    }

    protected override Expression<Func<Label, LabelDto>> Projection() =>
        label => new LabelDto(label.Id, label.Name);

    protected override IQueryable<Label> Scope(IQueryable<Label> query) =>
        query.Where(label => label.Name != "Hidden");

    protected override IQueryable<Label> Filter(IQueryable<Label> query, LabelListInput input) =>
        query.WhereIf(!string.IsNullOrEmpty(input.Prefix), label => label.Name.StartsWith(input.Prefix!));

    protected override IOrderedQueryable<Label> Sort(IQueryable<Label> query, string? sorting) =>
        sorting == "Name desc" ? query.OrderByDescending(label => label.Name) : query.OrderBy(label => label.Name);
}
