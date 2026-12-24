using Nexus.Application.Contracts.Pagination;
using Volo.Abp.Application.Services;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using Volo.Abp.Users;
using Nexus.File.Files;

namespace Nexus.File.Directories;

public class DirectoryAppService : ApplicationService, IDirectoryAppService
{
    private readonly DirectoryManager _manager;
    private readonly IDirectoryRepository _tree;
    private readonly IRepository<VirtualDirectory, Guid> _directories;
    private readonly ICurrentUser _user;
    private readonly IFileOperationContext _operations;

    public DirectoryAppService(IFileOperationContext operations, DirectoryManager manager, IDirectoryRepository tree,
        IRepository<VirtualDirectory, Guid> directories, ICurrentUser user)
    {
        _operations = operations;
        _manager = manager;
        _tree = tree;
        _directories = directories;
        _user = user;
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task<DirectoryDto> CreateAsync(DirectoryInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var directory = await _manager.CreateAsync(input.ParentId, input.Name, ct);
        return new DirectoryDto(directory.Id, directory.ParentId, directory.Name, directory.CreationSource, false, false);
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task<DirectoryDto> UpdateAsync(Guid id, DirectoryInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        return (await DescribeAsync([await _manager.UpdateAsync(id, input.ParentId, input.Name, ct)], ct))[0];
    }

    public virtual async Task<PageResultDto<DirectoryDto>> GetListAsync(DirectoryListInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var offset = input.GetOffset();
        if (input.ParentId.HasValue) await _manager.RequireAsync(input.ParentId.Value, ct);
        var query = (await _directories.GetQueryableAsync()).Where(d => d.ParentId == input.ParentId);
        if (input.Name != null) query = query.Where(d => d.Name == input.Name);
        var total = await AsyncExecuter.LongCountAsync(query, ct);
        var items = await AsyncExecuter.ToListAsync(query.OrderBy(d => d.Name).ThenBy(d => d.Id)
            .Skip(offset).Take(input.PageSize), ct);
        return new PageResultDto<DirectoryDto>(total, await DescribeAsync(items, ct));
    }

    public virtual async Task<DirectoryDto[]> GetPathAsync(Guid id, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        return await DescribeAsync(await _tree.GetPathAsync(id, ct), ct);
    }

    private async Task<DirectoryDto[]> DescribeAsync(IReadOnlyList<VirtualDirectory> items, CancellationToken ct)
    {
        var protection = await _tree.ProtectionAsync(items.Select(d => d.Id).ToArray(), ct);
        return items.Select(d => new DirectoryDto(d.Id, d.ParentId, d.Name, d.CreationSource,
            protection.Maintained.Contains(d.Id), protection.Roots.Contains(d.Id))).ToArray();
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task<DirectoryDeletionDto> DeleteAsync(Guid id, bool confirm, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        await _operations.SetAsync(_user.Id, ct);
        var taskId = await _manager.DeleteAsync(id, confirm, ct);
        return new DirectoryDeletionDto(taskId.HasValue ? "Pending" : "Completed", taskId);
    }
}
