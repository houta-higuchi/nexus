using Microsoft.EntityFrameworkCore;
using Nexus.File.Archives;
using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.File.EntityFrameworkCore.Archives;

public sealed class EfCoreArchiveRuleRepository : IArchiveRuleRepository, ITransientDependency
{
    private readonly IDbContextProvider<FileDbContext> _databases;

    public EfCoreArchiveRuleRepository(IDbContextProvider<FileDbContext> databases)
    {
        _databases = databases;
    }

    public async Task LockTagsAsync(Guid[] ids, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        var tags = await db.Tags.FromSqlInterpolated($"""
            SELECT * FROM "Tags" WHERE "Id" = ANY({ids}) ORDER BY "Id" FOR SHARE
            """).ToArrayAsync(ct);
        if (tags.Any(t => t.MergeSource)) throw new BusinessException(TagErrorCodes.InUse);
        if (tags.Length != ids.Length) throw new BusinessException(TagErrorCodes.Missing);
    }

    public async Task<ArchiveRule> LockAsync(Guid id, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        return await db.ArchiveRules.FromSqlInterpolated($"""
            SELECT * FROM "ArchiveRules" WHERE "Id" = {id} AND NOT "Deleting" FOR UPDATE
            """).SingleOrDefaultAsync(ct) ?? throw new BusinessException(ArchiveErrorCodes.Missing);
    }

    public async Task<ArchiveRule[]> LockReferencesAsync(Guid tagId, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        return await db.ArchiveRules.FromSqlInterpolated($"""
            SELECT r.* FROM "ArchiveRules" r JOIN "ArchiveRuleItems" i ON r."Id" = i."RuleId"
            WHERE i."TagId" = {tagId} AND NOT r."Deleting" ORDER BY r."Id" FOR UPDATE OF r
            """).ToArrayAsync(ct);
    }

    public async Task ClearItemsAsync(Guid ruleId, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        await db.ArchiveRuleItems.Where(i => i.RuleId == ruleId).ExecuteDeleteAsync(ct);
    }
}
