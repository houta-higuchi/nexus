using Nexus.File.Tasks;
using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Guids;

namespace Nexus.File.Directories;

public class DirectoryManager : DomainService
{
    private readonly IFileDirectoryRepository _locations;
    private readonly IRepository<FileTask, Guid> _tasks;
    private readonly IGuidGenerator _ids;
    private readonly IDirectoryRepository _tree;
    private readonly IRepository<VirtualDirectory, Guid> _directories;

    public DirectoryManager(IGuidGenerator ids, IDirectoryRepository tree, IRepository<FileTask, Guid> tasks,
        IFileDirectoryRepository locations, IRepository<VirtualDirectory, Guid> directories)
    {
        _ids = ids;
        _tasks = tasks;
        _locations = locations;
        _tree = tree;
        _directories = directories;
    }

    public virtual async Task RequireAsync(Guid id, CancellationToken ct)
    {
        if (!await _directories.AnyAsync(d => d.Id == id, ct))
            throw new BusinessException(DirectoryErrorCodes.Missing);
    }

    public virtual async Task<VirtualDirectory> CreateAsync(Guid? parentId, string name, CancellationToken ct)
    {
        var directory = new VirtualDirectory(_ids.Create(), parentId, name);
        await _tree.LockTreeAsync(ct);
        if (parentId.HasValue) await _tree.RequireWritableAsync(parentId.Value, ct);
        directory.RequireAvailable(await FindAsync(parentId, name, ct));
        return await _directories.InsertAsync(directory, cancellationToken: ct);
    }

    public virtual async Task<VirtualDirectory> UpdateAsync(Guid id, Guid? parentId, string name, CancellationToken ct)
    {
        await _tree.LockTreeAsync(ct);
        var directory = await _directories.FindAsync(id, cancellationToken: ct)
            ?? throw new BusinessException(DirectoryErrorCodes.Missing);
        await _tree.RequireWritableAsync(id, ct);
        await _tree.RequireUnmanagedAsync(id, false, ct);
        if (parentId.HasValue) await _tree.RequireWritableAsync(parentId.Value, ct);
        var path = parentId.HasValue ? await _tree.GetPathAsync(parentId.Value, ct) : [];
        directory.Relocate(path.Select(d => d.Id).ToArray(), name);
        directory.RequireAvailable(await FindAsync(parentId, name, ct));
        return await _directories.UpdateAsync(directory, cancellationToken: ct);
    }

    private Task<VirtualDirectory?> FindAsync(Guid? parentId, string name, CancellationToken ct) =>
        _directories.FindAsync(d => d.ParentId == parentId && d.Name == name, cancellationToken: ct);

    public virtual async Task<Guid?> DeleteAsync(Guid id, bool confirm, CancellationToken ct)
    {
        await _tree.LockTreeAsync(ct);
        await _tree.RequireUnmanagedAsync(id, true, ct);
        if (await _tree.LockAndCheckContentsAsync(id, ct) && !confirm)
            throw new BusinessException(DirectoryErrorCodes.NotEmpty);
        var pending = await _tasks.FindAsync(t => t.TargetId == id && t.Type == nameof(FileTaskGroup.BatchFiles)
            && t.Progress != null && t.Progress.StartsWith("DeleteDirectory")
            && (t.Status == "Pending" || t.Status == "Running" || t.Status == "Paused" || t.Status == "Failed"),
            cancellationToken: ct);
        if (pending != null) return pending.Id;
        if (confirm && await _tree.IsLargeAsync(id, ct))
        {
            var task = FileTask.DeleteDirectory(_ids.Create(), id);
            await _tasks.InsertAsync(task, cancellationToken: ct);
            return task.Id;
        }
        await _directories.DeleteAsync(id, cancellationToken: ct);
        return null;
    }

    public virtual async Task MoveAsync(Guid fileId, Guid from, Guid to, CancellationToken ct)
    {
        if (from == to || !await _locations.SetSourceAsync(fileId, from, null, false, ct))
            throw new BusinessException(DirectoryErrorCodes.ManualSourceRequired);
        await _locations.SetSourceAsync(fileId, to, null, true, ct);
    }
}
