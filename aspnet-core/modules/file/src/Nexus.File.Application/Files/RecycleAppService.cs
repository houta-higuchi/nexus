using Nexus.Application.Contracts.Pagination;
using Volo.Abp.Application.Services;
using Volo.Abp.Authorization;
using Volo.Abp.Timing;
using Volo.Abp.Uow;
using Volo.Abp.Users;

namespace Nexus.File.Files;

public class RecycleAppService : ApplicationService, IRecycleAppService
{
    private readonly ICurrentUser _user;
    private readonly IClock _clock;
    private readonly IRecycleRepository _bin;
    private readonly IFileOperationContext _operations;

    public RecycleAppService(ICurrentUser user, IClock clock, IRecycleRepository bin, IFileOperationContext operations)
    {
        _operations = operations;
        _user = user;
        _clock = clock;
        _bin = bin;
    }

    public virtual async Task<PageResultDto<RecycledFileDto>> GetListAsync(PageInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var offset = input.GetOffset();
        var files = await _bin.DeletedAsync();
        var total = await AsyncExecuter.LongCountAsync(files, ct);
        var page = files.OrderByDescending(f => f.DeletionTime).ThenByDescending(f => f.Id)
            .Skip(offset).Take(input.PageSize)
            .Select(f => new RecycledFileDto(f.Id, f.Name, f.DeletionTime ?? f.CreationTime, f.DeleterId, f.CurrentVersionNumber));
        return new PageResultDto<RecycledFileDto>(total, await AsyncExecuter.ToListAsync(page, ct));
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task DeleteAsync(Guid fileId, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        await _operations.SetAsync(_user.Id, ct);
        await _bin.DeleteAsync(fileId, _user.Id, _clock.Now, ct);
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task RestoreAsync(Guid fileId, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        await _operations.SetAsync(_user.Id, ct);
        await _bin.RestoreAsync(fileId, ct);
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task PurgeAsync(Guid fileId, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        await _operations.SetAsync(_user.Id, ct);
        await _bin.PurgeAsync(fileId, null, ct);
    }
}
