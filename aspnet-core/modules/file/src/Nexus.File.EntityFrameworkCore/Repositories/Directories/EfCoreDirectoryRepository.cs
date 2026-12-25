using Microsoft.EntityFrameworkCore;
using Nexus.File.Directories;
using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.File.EntityFrameworkCore.Directories;

public sealed class EfCoreDirectoryRepository : IDirectoryRepository, ITransientDependency
{
    private readonly IDbContextProvider<FileDbContext> _databases;

    public EfCoreDirectoryRepository(IDbContextProvider<FileDbContext> databases)
    {
        _databases = databases;
    }

    public async Task RequireUnmanagedAsync(Guid id, bool deleting, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        if (deleting)
        {
            var tree = Subtree(db, id);
            if (await db.ArchiveRules.AnyAsync(r => tree.Contains(r.RootDirectoryId), ct) ||
                await db.ArchiveRuleDirectories.AnyAsync(d => tree.Contains(d.DirectoryId), ct))
                throw new BusinessException(ArchiveErrorCodes.Maintained);
        }
        else if (await db.ArchiveRuleDirectories.AnyAsync(d => d.DirectoryId == id, ct))
            throw new BusinessException(ArchiveErrorCodes.Maintained);
    }

    public async Task<(Guid[] Maintained, Guid[] Roots)> ProtectionAsync(Guid[] ids, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        var maintained = await db.ArchiveRuleDirectories.Where(d => ids.Contains(d.DirectoryId))
            .Select(d => d.DirectoryId).Distinct().ToArrayAsync(ct);
        var roots = await db.ArchiveRules.Where(r => ids.Contains(r.RootDirectoryId))
            .Select(r => r.RootDirectoryId).Distinct().ToArrayAsync(ct);
        return (maintained, roots);
    }

    public async Task LockTreeAsync(CancellationToken ct)
    {
        // 移动不同节点也可能共同形成环。仅结构变更持有事务锁，不阻塞浏览或文件来源变更。
        var db = await _databases.GetDbContextAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7107, 1)", ct);
    }

    public async Task<VirtualDirectory[]> GetPathAsync(Guid id, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        var path = await db.Directories.FromSqlInterpolated($"""
            WITH RECURSIVE path AS (
                SELECT d.*, 0 AS depth FROM "Directories" d WHERE d."Id" = {id}
                UNION ALL
                SELECT d.*, p.depth + 1 FROM "Directories" d JOIN path p ON d."Id" = p."ParentId"
            )
            SELECT * FROM path ORDER BY depth DESC
            """).AsNoTracking().ToArrayAsync(ct);
        if (path.Length == 0) throw new BusinessException(DirectoryErrorCodes.Missing);
        return path;
    }

    public async Task<bool> LockAndCheckContentsAsync(Guid id, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        if (!await db.Directories.FromSqlInterpolated(
            $"""SELECT * FROM "Directories" WHERE "Id" = {id} FOR UPDATE""").AnyAsync(ct))
            throw new BusinessException(DirectoryErrorCodes.Missing);
        return await db.Directories.AnyAsync(d => d.ParentId == id, ct) ||
            await db.FileDirectories.AnyAsync(d => d.DirectoryId == id, ct);
    }

    private const int BatchSize = 500;

    public async Task<IQueryable<Guid>> SubtreeAsync(Guid id) =>
        Subtree(await _databases.GetDbContextAsync(), id);

    private static IQueryable<Guid> Subtree(FileDbContext db, Guid id) =>
        db.Database.SqlQuery<Guid>($"""
            WITH RECURSIVE tree AS (
                SELECT "Id" FROM "Directories" WHERE "Id" = {id}
                UNION ALL
                SELECT d."Id" FROM "Directories" d JOIN tree p ON d."ParentId" = p."Id"
            )
            SELECT "Id" AS "Value" FROM tree
            """);

    public async Task<bool> IsLargeAsync(Guid id, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        var tree = Subtree(db, id);
        var nodes = await tree.Take(BatchSize + 1).CountAsync(ct);
        if (nodes > BatchSize) return true;
        var remaining = BatchSize - nodes;
        return await db.FileDirectories.Where(d => tree.Contains(d.DirectoryId))
            .Take(remaining + 1).CountAsync(ct) > remaining;
    }

    public async Task<int> DeleteBatchAsync(Guid id, CancellationToken ct)
    {
        await LockTreeAsync(ct);
        var db = await _databases.GetDbContextAsync();
        var tree = Subtree(db, id);
        // 先分批解除关联，再从叶子向根清理。已提交的删除本身就是恢复位置。
        var links = db.FileDirectories.Where(d => tree.Contains(d.DirectoryId)).Take(BatchSize);
        var removed = await links.ExecuteDeleteAsync(ct);
        if (removed > 0) return removed;
        var leaves = db.Directories.Where(d => tree.Contains(d.Id) &&
            !db.Directories.Any(child => child.ParentId == d.Id)).Take(BatchSize);
        return await leaves.ExecuteDeleteAsync(ct);
    }

    public async Task RequireWritableAsync(Guid id, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        // 共享锁保护父链，避免校验后、来源提交前开始删除，或父节点被移动。
        var path = await db.Database.SqlQuery<Guid>($"""
            WITH RECURSIVE path AS (
                SELECT "Id", "ParentId" FROM "Directories" WHERE "Id" = {id}
                UNION ALL
                SELECT d."Id", d."ParentId" FROM "Directories" d JOIN path p ON d."Id" = p."ParentId"
            )
            SELECT d."Id" AS "Value" FROM "Directories" d JOIN path p ON d."Id" = p."Id" FOR SHARE OF d
            """).ToArrayAsync(ct);
        if (!path.Contains(id)) throw new BusinessException(DirectoryErrorCodes.Missing);
        if (await db.FileTasks.AnyAsync(t => t.Type == "BatchFiles" && t.Progress != null && t.Progress.StartsWith("DeleteDirectory")
            && (t.Status == "Pending" || t.Status == "Running" || t.Status == "Paused" || t.Status == "Failed") && path.Contains(t.TargetId), ct))
            throw new BusinessException(DirectoryErrorCodes.Deleting);
    }
}
