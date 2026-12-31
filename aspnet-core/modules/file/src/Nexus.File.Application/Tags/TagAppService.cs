using Nexus.File.Permissions;
using Volo.Abp.ObjectMapping;
using Nexus.File.Tasks;
using Nexus.Application.Contracts.Pagination;
using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using Volo.Abp.Users;

namespace Nexus.File.Tags;

public class TagAppService : ApplicationService, ITagAppService
{
    private readonly IObjectMapper<NexusFileApplicationModule> _mapper;
    private readonly TagMergeManager _merges;
    private readonly ICurrentUser _user;
    private readonly TagManager _manager;
    private readonly IRepository<Tag, Guid> _tags;
    private readonly IRepository<TagValue, Guid> _values;

    public TagAppService(ICurrentUser user, TagManager manager, IRepository<Tag, Guid> tags,
        IRepository<TagValue, Guid> values, TagMergeManager merges,
        IObjectMapper<NexusFileApplicationModule> mapper)
    {
        _mapper = mapper;
        _merges = merges;
        _user = user;
        _manager = manager;
        _tags = tags;
        _values = values;
    }

    private TagDto Describe(Tag tag) => _mapper.Map<Tag, TagDto>(tag);
    private TagValueDto Describe(TagValue value) => _mapper.Map<TagValue, TagValueDto>(value);

    public virtual async Task<PageResultDto<TagDto>> GetListAsync(PageInput input, CancellationToken ct)
    {
        _user.RequireFileAccess();
        var offset = input.GetOffset();
        var query = await _tags.GetQueryableAsync();
        return new PageResultDto<TagDto>(await AsyncExecuter.LongCountAsync(query, ct),
            await AsyncExecuter.ToListAsync(query.OrderBy(t => t.NormalizedName).ThenBy(t => t.Id)
                .Skip(offset).Take(input.PageSize).Select(t => new TagDto(t.Id, t.Name, t.Type, t.IsEnabled)), ct));
    }

    public virtual async Task<PageResultDto<TagValueDto>> GetValuesAsync(Guid id, PageInput input, CancellationToken ct)
    {
        _user.RequireFileAccess();
        var offset = input.GetOffset();
        if (!await _tags.AnyAsync(t => t.Id == id, ct)) throw new BusinessException(TagErrorCodes.Missing);
        var query = (await _values.GetQueryableAsync()).Where(v => v.TagId == id && v.ScopeId == null);
        return new PageResultDto<TagValueDto>(await AsyncExecuter.LongCountAsync(query, ct),
            await AsyncExecuter.ToListAsync(query.OrderBy(v => v.Value).ThenBy(v => v.Id)
                .Skip(offset).Take(input.PageSize).Select(v => new TagValueDto(v.Id, v.TagId, v.Value, v.IsEnabled)), ct));
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task<TagDto> CreateAsync(CreateTagInput input, CancellationToken ct)
    {
        _user.RequireFileAccess();
        return Describe(await _manager.CreateAsync(input.Name, input.Type, ct));
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task<TagDto> UpdateAsync(Guid id, UpdateTagInput input, CancellationToken ct)
    {
        _user.RequireFileAccess();
        return Describe(await _manager.UpdateAsync(id, input.Name, input.IsEnabled, ct));
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        _user.RequireFileAccess();
        await _manager.DeleteAsync(id, ct);
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task<TagValueDto> CreateValueAsync(Guid id, CreateTagValueInput input, CancellationToken ct)
    {
        _user.RequireFileAccess();
        return Describe(await _manager.CreateValueAsync(id, input.Value, ct));
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task<TagValueDto> UpdateValueAsync(Guid id, Guid valueId, UpdateTagValueInput input, CancellationToken ct)
    {
        _user.RequireFileAccess();
        return Describe(await _manager.UpdateValueAsync(id, valueId, input.IsEnabled, ct));
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task DeleteValueAsync(Guid id, Guid valueId, CancellationToken ct)
    {
        _user.RequireFileAccess();
        await _manager.DeleteValueAsync(id, valueId, ct);
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task<TaskReceiptDto> MergeAsync(Guid id, Guid targetId, CancellationToken ct)
    {
        _user.RequireFileAccess();
        return new TaskReceiptDto(await _merges.StartAsync(id, targetId, ct));
    }
}
