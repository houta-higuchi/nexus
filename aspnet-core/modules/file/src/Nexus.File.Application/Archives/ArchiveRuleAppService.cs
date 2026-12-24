using Nexus.Application.Contracts.Pagination;
using Volo.Abp.Application.Services;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using Volo.Abp.Users;

namespace Nexus.File.Archives;

public class ArchiveRuleAppService : ApplicationService, IArchiveRuleAppService
{
    private readonly IRepository<ArchiveException> _exceptions;
    private readonly ICurrentUser _user;
    private readonly ArchiveRuleManager _manager;
    private readonly IRepository<ArchiveRule, Guid> _rules;
    private readonly IRepository<ArchiveRuleItem> _items;

    public ArchiveRuleAppService(ICurrentUser user, ArchiveRuleManager manager,
        IRepository<ArchiveRule, Guid> rules, IRepository<ArchiveRuleItem> items, IRepository<ArchiveException> exceptions)
    {
        _user = user;
        _manager = manager;
        _rules = rules;
        _items = items;
        _exceptions = exceptions;
    }

    public virtual async Task<PageResultDto<ArchiveExceptionDto>> GetExceptionsAsync(PageInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var offset = input.GetOffset();
        var query = await _exceptions.GetQueryableAsync();
        return new PageResultDto<ArchiveExceptionDto>(await AsyncExecuter.LongCountAsync(query, ct),
            await AsyncExecuter.ToListAsync(query.OrderBy(e => e.RuleId).ThenBy(e => e.FileId)
                .Skip(offset).Take(input.PageSize).Select(e => new ArchiveExceptionDto(e.RuleId, e.FileId,
                    e.Revision, e.TagRevision, e.Error, e.TaskId)), ct));
    }

    public virtual async Task<PageResultDto<ArchiveRuleDto>> GetListAsync(PageInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var offset = input.GetOffset();
        var rules = (await _rules.GetQueryableAsync()).Where(r => !r.Deleting);
        var items = await _items.GetQueryableAsync();
        return new PageResultDto<ArchiveRuleDto>(await AsyncExecuter.LongCountAsync(rules, ct),
            await AsyncExecuter.ToListAsync(rules.OrderBy(r => r.Name).ThenBy(r => r.Id).Skip(offset).Take(input.PageSize)
                .Select(r => new ArchiveRuleDto(r.Id, r.Name, r.RootDirectoryId,
                    items.Where(i => i.RuleId == r.Id).OrderBy(i => i.SortOrder).Select(i => i.TagId).ToArray(),
                    r.IsEnabled, r.Revision)), ct));
    }

    [UnitOfWork(isTransactional: true)]
    public virtual Task<ArchiveRuleDto> CreateAsync(ArchiveRuleInput input, CancellationToken ct) =>
        SaveAsync(null, input, ct);

    [UnitOfWork(isTransactional: true)]
    public virtual Task<ArchiveRuleDto> UpdateAsync(Guid id, ArchiveRuleInput input, CancellationToken ct) =>
        SaveAsync(id, input, ct);

    [UnitOfWork(isTransactional: true)]
    public virtual Task DeleteAsync(Guid id, long revision, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        return _manager.DeleteAsync(id, revision, ct);
    }

    private async Task<ArchiveRuleDto> SaveAsync(Guid? id, ArchiveRuleInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var rule = await _manager.SaveAsync(id, input.Name, input.RootDirectoryId, input.TagIds,
            input.IsEnabled, input.Revision, ct);
        return new ArchiveRuleDto(rule.Id, rule.Name, rule.RootDirectoryId, input.TagIds, rule.IsEnabled, rule.Revision);
    }
}
