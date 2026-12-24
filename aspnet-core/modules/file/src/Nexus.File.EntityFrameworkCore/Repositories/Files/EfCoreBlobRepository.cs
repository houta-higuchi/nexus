using Volo.Abp;
using Nexus.File.Errors;
using Microsoft.EntityFrameworkCore;
using Nexus.File.Files;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.File.EntityFrameworkCore.Files;

public sealed class EfCoreBlobRepository : IBlobRepository, ITransientDependency
{
    private readonly IDbContextProvider<FileDbContext> _databases;

    public EfCoreBlobRepository(IDbContextProvider<FileDbContext> databases)
    {
        _databases = databases;
    }

    public async Task<Blob> GetOrInsertAsync(Blob candidate, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        var blobs = await db.Blobs.FromSqlInterpolated($"""
            INSERT INTO "Blobs" ("Id", "StorageId", "ObjectKey", "Sha256", "FileSize")
            VALUES ({candidate.Id}, {candidate.StorageId}, {candidate.ObjectKey}, {candidate.Sha256}, {candidate.FileSize})
            ON CONFLICT ("StorageId", "Sha256", "FileSize") DO UPDATE
                SET "UnreferencedAt" = NULL WHERE NOT "Blobs"."Deleting"
            RETURNING *
            """).AsNoTracking().ToArrayAsync(ct);
        return blobs.SingleOrDefault() ?? throw new BusinessException(UploadErrorCodes.UploadUnavailable);
    }

    public async Task RequireReferenceAsync(Guid id, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        if (await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "Blobs" SET "UnreferencedAt" = NULL WHERE "Id" = {id} AND NOT "Deleting"
            """, ct) != 1) throw new BusinessException(UploadErrorCodes.UploadUnavailable);
    }

    public async Task<bool> ReserveThumbnailAsync(Guid id, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "BlobThumbnails" ("Id") VALUES ({id}) ON CONFLICT DO NOTHING
            """, ct) == 1;
    }
}
