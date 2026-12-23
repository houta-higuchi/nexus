using System.Linq.Expressions;
using Nexus.Application.Services;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.ObjectMapping;

namespace Nexus.Application.Tests.Labels;

public class LabelAppService :
    NexusCrudAppService<Label, LabelDto, Guid, LabelListInput, CreateLabelInput, RenameLabelInput>, ILabelAppService
{
    private readonly HashSet<NexusOperation> _permissions;
    private readonly IGuidGenerator _ids;

    public LabelAppService(IRepository<Label, Guid> repository,
        IObjectMapper<NexusApplicationTestsModule> mapper, HashSet<NexusOperation> permissions,
        IGuidGenerator ids) : base(repository, mapper)
    {
        _permissions = permissions;
        _ids = ids;
    }

    protected override Task AuthorizeAsync(NexusOperation operation, CancellationToken cancellationToken)
    {
        if (!_permissions.Contains(operation)) throw new AbpAuthorizationException();
        return Task.CompletedTask;
    }

    protected override Expression<Func<Label, LabelDto>> Projection() =>
        label => new LabelDto(label.Id, label.Name);

    protected override Task<Label> CreateEntityAsync(CreateLabelInput input, CancellationToken cancellationToken) =>
        Task.FromResult(new Label(_ids.Create(), input.Name));

    protected override Task UpdateEntityAsync(Label entity, RenameLabelInput input, CancellationToken cancellationToken)
    {
        entity.Rename(input.Name);
        return Task.CompletedTask;
    }
}
