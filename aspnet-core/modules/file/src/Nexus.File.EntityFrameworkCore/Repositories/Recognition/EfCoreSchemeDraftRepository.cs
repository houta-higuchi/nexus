using Microsoft.EntityFrameworkCore;
using Nexus.File.Recognition;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.File.EntityFrameworkCore.Recognition;

public sealed class EfCoreSchemeDraftRepository : ISchemeDraftRepository, ITransientDependency
{
    private readonly IDbContextProvider<FileDbContext> _databases;

    public EfCoreSchemeDraftRepository(IDbContextProvider<FileDbContext> databases)
    {
        _databases = databases;
    }

    public async Task LockAsync(Guid schemeId, CancellationToken ct)
    {
        // 首次保存还没有可锁定的行。按方案串行化同一修订的读写。
        var db = await _databases.GetDbContextAsync();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(7114, hashtext({schemeId}::text))", ct);
    }
}
