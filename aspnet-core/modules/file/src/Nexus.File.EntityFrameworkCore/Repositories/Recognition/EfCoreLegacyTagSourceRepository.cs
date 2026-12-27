using Microsoft.EntityFrameworkCore;
using Nexus.File.Recognition;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.File.EntityFrameworkCore.Recognition;

public sealed class EfCoreLegacyTagSourceRepository : ILegacyTagSourceRepository, ITransientDependency
{
    private readonly IDbContextProvider<FileDbContext> _databases;

    public EfCoreLegacyTagSourceRepository(IDbContextProvider<FileDbContext> databases)
    {
        _databases = databases;
    }

    public async Task<bool> HasActiveLinksAsync(Guid[] linkIds, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        return await db.Database.SqlQuery<Guid>($"""
            SELECT "FileTagId" AS "Value" FROM "LegacyTagSources"
            WHERE "FileTagId" = ANY({linkIds}) AND "WithdrawnAt" IS NULL
            """).AnyAsync(ct);
    }

    public async Task<bool> HasActiveTagAsync(Guid tagId, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        return await db.Database.SqlQuery<Guid>($"""
            SELECT "FileTagId" AS "Value" FROM "LegacyTagSources"
            WHERE "TagId" = {tagId} AND "WithdrawnAt" IS NULL
            """).AnyAsync(ct);
    }

    public async Task<bool> IsActiveAsync(Guid fileId, Guid versionId, long tagRevision, Guid tagId, Guid? tagValueId,
        CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        var active = db.Database.SqlQuery<Guid>($"""
            SELECT "FileTagId" AS "Value" FROM "LegacyTagSources"
            WHERE "FileId" = {fileId} AND "WithdrawnAt" IS NULL
            """);
        return await (from file in db.Files
                      join tag in db.FileTags on file.Id equals tag.FileId
                      join source in active on tag.Id equals source
                      where file.Id == fileId && file.CurrentVersionId == versionId && file.TagRevision == tagRevision
                          && tag.TagId == tagId && tag.TagValueId == tagValueId
                      select source).AnyAsync(ct);
    }
}
