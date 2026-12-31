using Microsoft.EntityFrameworkCore;
using Nexus.File.VersionGrants;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.File.EntityFrameworkCore.VersionGrants;

public sealed class EfCoreVersionGrantRepository : IVersionGrantRepository, ITransientDependency
{
    private readonly IDbContextProvider<FileDbContext> databases;

    public EfCoreVersionGrantRepository(IDbContextProvider<FileDbContext> databases)
    {
        this.databases = databases;
    }

    public async Task<List<VersionChoice>> ChoicesAsync(Guid? file, GrantAssignment[] assignments, CancellationToken ct,
        Guid[]? versions = null, int offset = 0)
    {
        if (assignments.Length == 0) return [];
        var db = await databases.GetDbContextAsync();
        var roles = assignments.Select(a => a.RoleId).ToArray();
        var organizations = assignments.Select(a => a.OrganizationId).ToArray();
        var selected = versions ?? Array.Empty<Guid>();
        // 单租户 File 库，显式排除软删除文件。仅在授权行上计算修订，重复来源只产生一条选项。
        // 同一语句快照绑定文件元数据、当前指针和全部命中许可，应用层最多接收一页和一个后继项。
        return await db.Database.SqlQuery<VersionChoice>($"""
            WITH scope AS (
              SELECT DISTINCT * FROM unnest({roles}, {organizations}) AS a(role,org)
            ), visible AS (
              SELECT f."Id" AS "File", v."Id" AS "Version", f."Name", v."VersionNumber" AS "Number",
                v."ContentType" AS "Type", f."CurrentVersionId" = v."Id" AS "Current",
                bit_xor(hashtextextended(ROW(f."Id", v."Id", f."Name", v."VersionNumber", v."ContentType",
                  f."CurrentVersionId" = v."Id", g."Id")::text, 0)) AS stamp
              FROM "Files" f JOIN "FileVersions" v ON v."FileId"=f."Id"
                JOIN "VersionGrants" g ON g."FileId"=f."Id"
                JOIN scope a ON a.role=g."RoleId" AND a.org IS NOT DISTINCT FROM g."OrganizationId"
              WHERE NOT f."IsDeleted" AND g."RevokedAt" IS NULL AND g."Purpose"='qa' AND g."Principal"='user'
                AND ((g."VersionScope"='wholeFile' AND g."VersionId" IS NULL) OR
                     (g."VersionScope"='fixed' AND g."VersionId"=v."Id"))
                AND CASE WHEN {versions != null} THEN v."Id"=ANY({selected})
                         WHEN {file.HasValue} THEN f."Id"={file.GetValueOrDefault()}
                         ELSE f."CurrentVersionId"=v."Id" END
              GROUP BY f."Id",v."Id"
            )
            SELECT "File", "Version", "Name", "Number", "Type", "Current",
              bit_xor(stamp) OVER () AS "Revision"
            FROM visible ORDER BY "File", "Number" DESC OFFSET {offset} LIMIT 51
            """).ToListAsync(ct);
    }

    public async Task<bool> ExistsAsync(Guid file, Guid? version, bool write, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        // Serialize against version changes and deletion. Never link a grant through a blob or a version number.
        var files = write ? db.Files.FromSqlInterpolated($"""SELECT * FROM "Files" WHERE "Id" = {file} FOR UPDATE""")
            : db.Files.AsNoTracking();
        return await files.AnyAsync(f => f.Id == file &&
            (!version.HasValue || db.FileVersions.Any(v => v.Id == version && v.FileId == f.Id)), ct);
    }

    private static IQueryable<VersionGrant> Active(FileDbContext db, Guid file, Guid? version, Guid? org) =>
        db.Set<VersionGrant>().Where(g => g.FileId == file && g.VersionId == version &&
            g.VersionScope == (version.HasValue ? "fixed" : "wholeFile") &&
            g.OrganizationId == org && g.RevokedAt == null);

    public async Task<List<VersionGrant>> ListAsync(Guid file,
        IEnumerable<(Guid? Version, Guid? Organization, string Purpose, string Principal)> ranges,
        Guid? grantId, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var rows = db.Set<VersionGrant>().Where(g => false);
        foreach (var group in ranges.GroupBy(r => (r.Version, r.Organization, r.Principal)))
        {
            var (version, org, principal) = group.Key;
            var purposes = group.Select(r => r.Purpose).Distinct().ToArray();
            rows = rows.Concat(Active(db, file, version, org)
                .Where(g => g.Principal == principal && purposes.Contains(g.Purpose)));
        }
        return grantId.HasValue ? await rows.Where(g => g.Id == grantId).ToListAsync(ct) :
            await rows.AsNoTracking().OrderBy(g => g.Id).ToListAsync(ct);
    }

    public async Task<Guid> GrantAsync(VersionGrant candidate, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var id = await Active(db, candidate.FileId, candidate.VersionId, candidate.OrganizationId)
            .Where(g => g.Principal == candidate.Principal && g.RoleId == candidate.RoleId && g.Purpose == candidate.Purpose)
            .Select(g => (Guid?)g.Id).SingleOrDefaultAsync(ct);
        if (id.HasValue) return id.Value;
        db.Set<VersionGrant>().Add(candidate);
        return candidate.Id;
    }

    public async Task<List<VersionGrant>> MatchAsync(Guid file, Guid version,
        IEnumerable<(Guid Role, Guid? Organization)> assignments, string purpose, string principal, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var active = db.Set<VersionGrant>().AsNoTracking().Where(g => g.FileId == file && g.RevokedAt == null &&
            g.Principal == principal && g.Purpose == purpose &&
            (g.VersionScope == "fixed" && g.VersionId == version ||
             g.VersionScope == "wholeFile" && g.VersionId == null));
        var visible = active.Where(g => false);
        foreach (var group in assignments.GroupBy(a => a.Organization))
        {
            var org = group.Key;
            var roles = group.Select(a => a.Role).Distinct().ToArray();
            visible = visible.Concat(active.Where(g => g.OrganizationId == org && roles.Contains(g.RoleId)));
        }
        return await visible.ToListAsync(ct);
    }
}
