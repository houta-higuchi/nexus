using Nexus.Application.Contracts.Pagination;
using Volo.Abp.Application.Services;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using Volo.Abp.Users;

namespace Nexus.File.Directories;

public class DirectoryAppService : ApplicationService, IDirectoryAppService
{
    private readonly DirectoryManager _manager;
    private readonly IDirectoryRepository _tree;
    private readonly IRepository<VirtualDirectory, Guid> _directories;
    private readonly ICurrentUser _user;

    public DirectoryAppService(DirectoryManager manager, IDirectoryRepository tree,
        IRepository<VirtualDirectory, Guid> directories, ICurrentUser user)
    {
        _manager = manager;
        _tree = tree;
        _directories = directories;
        _user = user;
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task<DirectoryDto> CreateAsync(DirectoryInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        return Describe(await _manager.CreateAsync(input.ParentId, input.Name, ct));
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task<DirectoryDto> UpdateAsync(Guid id, DirectoryInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        return Describe(await _manager.UpdateAsync(id, input.ParentId, input.Name, ct));
    }

    public virtual async Task<PageResultDto<DirectoryDto>> GetListAsync(DirectoryListInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var offset = input.GetOffset();
        if (input.ParentId.HasValue) await _manager.RequireAsync(input.ParentId.Value, ct);
        var query = (await _directories.GetQueryableAsync()).Where(d => d.ParentId == input.ParentId);
        var total = await AsyncExecuter.LongCountAsync(query, ct);
        var items = await AsyncExecuter.ToListAsync(query.OrderBy(d => d.Name).ThenBy(d => d.Id)
            .Skip(offset).Take(input.PageSize).Select(d => new DirectoryDto(d.Id, d.ParentId, d.Name, d.CreationSource)), ct);
        return new PageResultDto<DirectoryDto>(total, items);
    }

    public virtual async Task<DirectoryDto[]> GetPathAsync(Guid id, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        return (await _tree.GetPathAsync(id, ct)).Select(Describe).ToArray();
    }

    private static DirectoryDto Describe(VirtualDirectory d) => new DirectoryDto(d.Id, d.ParentId, d.Name, d.CreationSource);

    [UnitOfWork(isTransactional: true)]
    public virtual async Task<DirectoryDeletionDto> DeleteAsync(Guid id, bool confirm, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var taskId = await _manager.DeleteAsync(id, confirm, ct);
        return new DirectoryDeletionDto(taskId.HasValue ? "Pending" : "Completed", taskId);
    }
}
