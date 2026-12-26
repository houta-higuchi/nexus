using Microsoft.EntityFrameworkCore;
using Nexus.File.FileReads;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.File.EntityFrameworkCore.FileReads;

public sealed class EfCoreSourceRepository : ISourceRepository, ITransientDependency
{
    private readonly IDbContextProvider<FileDbContext> databases;

    public EfCoreSourceRepository(IDbContextProvider<FileDbContext> databases)
    {
        this.databases = databases;
    }

    public async Task<long?> RevisionAsync(string tenant, Guid scope, string client, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Database.SqlQuery<long?>($"""
            SELECT revision AS "Value" FROM source_subscription WHERE enabled AND tenant={tenant}
              AND scope={scope} AND client={client}
            """).SingleOrDefaultAsync(ct);
    }

    public async Task<SourceMember[]> MembersAsync(Guid[] roles, Guid[] names, Guid after, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        IQueryable<Nexus.File.Files.FileVersion> Allowed(Guid[] roleIds) =>
            db.FileVersions.Where(v => db.Set<Nexus.File.VersionGrants.VersionGrant>().Any(g =>
            g.FileId == v.FileId && g.RevokedAt == null && roleIds.Contains(g.RoleId) && g.OrganizationId == null &&
            g.Purpose == "index" && g.Principal == "index" &&
            (g.VersionScope == "wholeFile" && g.VersionId == null || g.VersionScope == "fixed" && g.VersionId == v.Id)));
        var visible = Allowed(roles);
        var named = Allowed(names);
        var page = await db.Files.Where(f => f.Id.CompareTo(after) > 0 && visible.Any(v => v.FileId == f.Id))
            .OrderBy(f => f.Id).Select(f => new { f.Id, Name = named.Any(v => v.FileId == f.Id) ? f.Name : null, f.CurrentVersionId }).Take(101).ToArrayAsync(ct);
        var ids = page.Select(f => f.Id).ToArray();
        var versions = await visible.Where(v => ids.Contains(v.FileId)).OrderBy(v => v.VersionNumber)
            .Select(v => new { v.FileId, v.Id, v.ContentType }).ToArrayAsync(ct);
        var tags = await db.FileTags.Where(t => ids.Contains(t.FileId)).OrderBy(t => t.TagId)
            .Select(t => new { t.FileId, t.TagId }).ToArrayAsync(ct);
        var links = await db.FileDirectories.Where(d => ids.Contains(d.FileId)).OrderBy(d => d.DirectoryId)
            .Select(d => new { d.FileId, d.DirectoryId }).ToArrayAsync(ct);
        var tree = await db.Directories.FromSqlInterpolated($"""
            WITH RECURSIVE paths AS (
                SELECT d.* FROM "Directories" d JOIN "FileDirectories" l ON l."DirectoryId" = d."Id"
                WHERE l."FileId" = ANY({ids})
                UNION
                SELECT d.* FROM "Directories" d JOIN paths p ON p."ParentId" = d."Id"
            )
            SELECT * FROM paths
            """).AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.ParentId, ct);
        Guid[] Path(Guid? id)
        {
            var ancestors = new Stack<Guid>();
            var visited = new HashSet<Guid>();
            while (id is Guid key)
            {
                if (!visited.Add(key) || !tree.TryGetValue(key, out id)) throw new InvalidOperationException();
                ancestors.Push(key);
            }
            return ancestors.ToArray();
        }
        return page.Select(f =>
        {
            var granted = versions.Where(v => v.FileId == f.Id).ToArray();
            var type = granted.Select(v => v.ContentType).Distinct().Single();
            if (string.IsNullOrWhiteSpace(type)) throw new InvalidOperationException();
            var allowed = granted.Select(v => v.Id).ToArray();
            return new SourceMember(f.Id, f.Name, type,
                links.Where(d => d.FileId == f.Id).Select(d => Path(d.DirectoryId)).ToArray(),
                tags.Where(t => t.FileId == f.Id).Select(t => t.TagId).Distinct().ToArray(),
                allowed, allowed.Contains(f.CurrentVersionId) ? f.CurrentVersionId : null);
        }).ToArray();
    }

    public async Task<Guid?> PendingAsync(Guid scope, string tenant, string client, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Database.SqlQuery<Guid?>($"""
            SELECT id AS "Value" FROM source_notice JOIN source_subscription USING (scope,tenant,client)
            WHERE scope={scope} AND tenant={tenant} AND client={client} AND enabled
            ORDER BY source_notice.revision LIMIT 1
            """).SingleOrDefaultAsync(ct);
    }

    public async Task<(long Revision, string Kind)?> NoticeAsync(Guid id, Guid scope, string tenant, string client, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var row = await db.Database.SqlQuery<string>($"""
            SELECT json_build_array(source_notice.revision,kind)::text AS "Value"
            FROM source_notice JOIN source_subscription USING (scope,tenant,client)
            WHERE scope={scope} AND tenant={tenant} AND client={client} AND enabled AND id={id}
            """).SingleOrDefaultAsync(ct);
        if (row == null) return null;
        using var document = System.Text.Json.JsonDocument.Parse(row);
        return (document.RootElement[0].GetInt64(), document.RootElement[1].GetString()!);
    }

    public async Task ConfirmAsync(Guid id, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM source_notice WHERE id={id}", ct);
    }
}
