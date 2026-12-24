using Microsoft.EntityFrameworkCore;
using Nexus.File.Files;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.File.EntityFrameworkCore.Files;

public sealed class EfCoreFileSearchRepository : IFileSearchRepository, ITransientDependency
{
    private readonly IDbContextProvider<FileDbContext> _databases;

    public EfCoreFileSearchRepository(IDbContextProvider<FileDbContext> databases)
    {
        _databases = databases;
    }

    public async Task<IQueryable<Guid>> FromSourceAsync(string source) =>
        (await _databases.GetDbContextAsync()).Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value" FROM "Files" WHERE "Properties" ->> 'source' = {source}
            """);
}
