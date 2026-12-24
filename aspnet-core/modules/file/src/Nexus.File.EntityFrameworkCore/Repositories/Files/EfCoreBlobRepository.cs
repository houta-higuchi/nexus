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
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Blobs" ("Id", "StorageId", "ObjectKey", "Sha256", "FileSize")
            VALUES ({candidate.Id}, {candidate.StorageId}, {candidate.ObjectKey}, {candidate.Sha256}, {candidate.FileSize})
            ON CONFLICT ("StorageId", "Sha256", "FileSize") DO NOTHING
            """, ct);
        if (inserted == 1) return candidate;
        return await db.Blobs.SingleAsync(b => b.StorageId == candidate.StorageId &&
            b.Sha256 == candidate.Sha256 && b.FileSize == candidate.FileSize, ct);
    }
}
