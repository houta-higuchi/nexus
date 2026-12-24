using Microsoft.EntityFrameworkCore;
using Nexus.File.Directories;
using Nexus.File.Errors;
using Nexus.File.Files;
using Nexus.File.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Guids;

namespace Nexus.File.EntityFrameworkCore.Files;

public sealed class EfCoreRecycleRepository : IRecycleRepository, ITransientDependency
{
    private readonly IDbContextProvider<FileDbContext> _databases;
    private readonly IFileDirectoryRepository _links;
    private readonly IGuidGenerator _ids;

    public EfCoreRecycleRepository(IDbContextProvider<FileDbContext> databases, IFileDirectoryRepository links, IGuidGenerator ids)
    {
        _databases = databases;
        _links = links;
        _ids = ids;
    }

    public async Task<IQueryable<StoredFile>> DeletedAsync() =>
        (await _databases.GetDbContextAsync()).Files.IgnoreQueryFilters().Where(f => f.IsDeleted).AsNoTracking();

    public async Task DeleteAsync(Guid id, Guid? actor, DateTime now, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        // 先锁文件，后用新快照读取手动来源，避免等待期间漏掉刚刚提交的关联。
        if (!await db.Files.FromSqlInterpolated($"""SELECT * FROM "Files" WHERE "Id" = {id} FOR UPDATE""").AnyAsync(ct))
            throw new BusinessException(UploadErrorCodes.FileMissing);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "Files" SET "IsDeleted" = true, "DeletionTime" = {now}, "DeleterId" = {actor},
                "ConcurrencyStamp" = gen_random_uuid()::text,
                "ManualDirectories" = ARRAY(SELECT d."DirectoryId" FROM "FileDirectories" d
                    JOIN "FileDirectorySources" s ON s."FileDirectoryId" = d."Id"
                    WHERE d."FileId" = {id} AND s."RuleId" IS NULL)
            WHERE "Id" = {id};
            DELETE FROM "FileDirectories" WHERE "FileId" = {id};
            DELETE FROM "ArchiveExceptions" WHERE "FileId" = {id};
            """, ct);
    }

    public async Task RestoreAsync(Guid id, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        var manual = await db.Database.SqlQuery<Guid>($"""
            WITH restored AS (
                UPDATE "Files" SET "IsDeleted" = false, "DeletionTime" = NULL, "DeleterId" = NULL,
                    "ConcurrencyStamp" = gen_random_uuid()::text
                WHERE "Id" = {id} AND "IsDeleted" RETURNING "ManualDirectories"
            ) SELECT unnest(array_prepend({id}, "ManualDirectories")) AS "Value" FROM restored
            """).ToArrayAsync(ct);
        if (manual.Length == 0) throw new BusinessException(UploadErrorCodes.FileMissing);
        foreach (var directoryId in manual.Skip(1))
        {
            try
            {
                await _links.SetSourceAsync(id, directoryId, null, true, ct);
            }
            catch (BusinessException error) when (error.Code is DirectoryErrorCodes.Missing or DirectoryErrorCodes.Deleting)
            {
                // 已删除或正在删除的目录不可恢复。
            }
        }
        await db.Database.ExecuteSqlInterpolatedAsync($"""UPDATE "Files" SET "ManualDirectories" = NULL WHERE "Id" = {id}""", ct);
        db.FileTasks.Add(new FileTask(_ids.Create(), id));
    }

    public async Task PurgeAsync(Guid id, DateTime? cutoff, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        if (!await db.Files.FromSqlInterpolated($"""
            SELECT * FROM "Files" WHERE "Id" = {id} AND "IsDeleted"
                AND ({cutoff}::timestamptz IS NULL OR "DeletionTime" <= {cutoff}) FOR UPDATE
            """).IgnoreQueryFilters().AnyAsync(ct))
        {
            if (cutoff.HasValue) return;
            throw new BusinessException(UploadErrorCodes.FileMissing);
        }
        // 同一内容可能同时失去多个文件引用。锁序固定，随后重新检查实际版本。
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT "Id" FROM "Blobs" WHERE "Id" IN
                (SELECT "BlobId" FROM "FileVersions" WHERE "FileId" = {id}) ORDER BY "Id" FOR UPDATE;
            UPDATE "Blobs" b SET "UnreferencedAt" = clock_timestamp()
            WHERE b."Id" IN (SELECT "BlobId" FROM "FileVersions" WHERE "FileId" = {id})
                AND NOT EXISTS (SELECT FROM "FileVersions" WHERE "BlobId" = b."Id" AND "FileId" <> {id});
            DELETE FROM "FileVersions" WHERE "FileId" = {id};
            DELETE FROM "Files" WHERE "Id" = {id};
            """, ct);
    }
}
