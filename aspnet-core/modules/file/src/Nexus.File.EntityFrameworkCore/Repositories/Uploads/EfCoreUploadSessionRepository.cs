using Microsoft.EntityFrameworkCore;
using Nexus.File.Errors;
using Nexus.File.Uploads;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.File.EntityFrameworkCore.Uploads;

public sealed class EfCoreUploadSessionRepository : IUploadSessionRepository, ITransientDependency
{
    private readonly IDbContextProvider<FileDbContext> _databases;

    public EfCoreUploadSessionRepository(IDbContextProvider<FileDbContext> databases)
    {
        _databases = databases;
    }

    public async Task LockRequestAsync(string key, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        // 首次创建时还没有映射行，按请求键串行登记，事务结束自动释放。
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }

    public async Task<UploadSession> LockAsync(Guid uploadId, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        return await db.UploadSessions.FromSqlInterpolated(
                $"""SELECT * FROM "UploadSessions" WHERE "Id" = {uploadId} FOR UPDATE""")
            .SingleOrDefaultAsync(ct) ?? throw new BusinessException(UploadErrorCodes.UploadMissing);
    }
}
