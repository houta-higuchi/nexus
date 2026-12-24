using Microsoft.EntityFrameworkCore;
using Nexus.File.Errors;
using Nexus.File.Storage;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.File.EntityFrameworkCore.Storage;

public sealed class EfCoreStorageRepository : IStorageRepository, ITransientDependency
{
    private readonly IDbContextProvider<FileDbContext> _databases;

    public EfCoreStorageRepository(IDbContextProvider<FileDbContext> databases)
    {
        _databases = databases;
    }

    public async Task LockConfigurationAsync(CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(4812, 1)", ct);
    }

    public async Task<StorageInstance> DefaultAsync(CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        return await db.StorageInstances.FromSqlRaw("""
            SELECT * FROM "StorageInstances" WHERE "IsDefault" AND "Status" = 'Enabled' FOR SHARE
            """).SingleOrDefaultAsync(ct) ?? throw new BusinessException(UploadErrorCodes.DefaultStorageUnavailable);
    }

    public async Task<StorageInstance> RequireWritableAsync(Guid id, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        var storage = await db.StorageInstances.FromSqlInterpolated(
            $"""SELECT * FROM "StorageInstances" WHERE "Id" = {id} FOR SHARE""")
            .AsNoTracking().SingleOrDefaultAsync(ct) ?? throw new BusinessException(UploadErrorCodes.UploadUnavailable);
        storage.RequireWritable();
        return storage;
    }

    // 每次物理写入只占用连接，不跨存储 I/O 持有事务。异常或断线时释放会话锁。
    public async Task<T> WriteAsync<T>(Guid id, Guid? uploadId, bool requireEnabled, Func<StorageInstance, Task<T>> write,
        CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_lock_shared(hashtextextended({id}::text, 4812))", ct);
            if (uploadId is Guid session)
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_lock_shared(hashtextextended({session}::text, 7113))", ct);
                if (!await db.UploadSessions.AnyAsync(u => u.Id == session && u.StorageId == id &&
                    u.Status != "Completed" && u.Status != "Expired" && u.Status != "Cancelled", ct))
                    throw new BusinessException(UploadErrorCodes.UploadConflict);
            }
            var storage = await db.StorageInstances.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, ct);
            if (storage == null || requireEnabled && storage.Status != "Enabled")
                throw new BusinessException(UploadErrorCodes.DefaultStorageUnavailable);
            storage.RequireWritable();
            return await write(storage);
        }
        finally
        {
            try
            {
                if (uploadId is Guid session)
                    await db.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT pg_advisory_unlock_shared(hashtextextended({session}::text, 7113))", CancellationToken.None);
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_unlock_shared(hashtextextended({id}::text, 4812))", CancellationToken.None);
            }
            finally
            {
                await db.Database.CloseConnectionAsync();
            }
        }
    }

    public async Task EnsureIdleAsync(Guid id, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        if (!await db.Database.SqlQuery<bool>(
            $"""SELECT pg_try_advisory_xact_lock(hashtextextended({id}::text, 4812)) AS "Value" """).SingleAsync(ct))
            throw new BusinessException(StorageErrorCodes.Conflict);
    }

    public async Task BindLocationAsync(Guid id, string location, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        // 旧配置首次写入时固定位置。竞争者须使用同一位置，不能用新配置覆盖已有绑定。
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "StorageInstances" SET "BoundLocation" = {location}
            WHERE "Id" = {id} AND "BoundLocation" IS NULL AND NOT EXISTS
                (SELECT 1 FROM "StorageInstances" WHERE "BoundLocation" = {location})
            """, ct);
        if (!await db.StorageInstances.AnyAsync(s => s.Id == id && s.BoundLocation == location, ct))
            throw new BusinessException(UploadErrorCodes.DefaultStorageUnavailable);
    }
}
