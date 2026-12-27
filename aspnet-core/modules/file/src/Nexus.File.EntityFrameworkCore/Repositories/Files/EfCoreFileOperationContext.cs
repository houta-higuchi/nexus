using Microsoft.EntityFrameworkCore;
using Nexus.File.Files;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.File.EntityFrameworkCore.Files;

public sealed class EfCoreFileOperationContext : IFileOperationContext, ITransientDependency
{
    private readonly IDbContextProvider<FileDbContext> _databases;

    public EfCoreFileOperationContext(IDbContextProvider<FileDbContext> databases)
    {
        _databases = databases;
    }

    public async Task SetAsync(Guid? actor, CancellationToken ct, Guid? source = null, bool manualTagEdit = false)
    {
        var db = await _databases.GetDbContextAsync();
        if (db.Database.CurrentTransaction == null) throw new InvalidOperationException("操作历史需要事务。");
        // 只在本事务内供业务变更触发器读取。不得沿用池中上一请求的身份。
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT set_config('file.actor', {actor.ToString()}, true), set_config('file.source', {source.ToString()}, true),
                set_config('file.manual_tag_edit', {(manualTagEdit ? "true" : "false")}, true)
            """, ct);
    }
}
