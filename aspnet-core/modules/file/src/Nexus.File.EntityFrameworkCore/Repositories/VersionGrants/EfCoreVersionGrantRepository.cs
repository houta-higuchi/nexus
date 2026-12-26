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
        Guid[]? versions = null)
    {
        if (assignments.Length == 0) return [];
        var db = await databases.GetDbContextAsync();
        var active = db.Set<VersionGrant>().Where(g => g.Purpose == "qa" && g.Principal == "user" && g.RevokedAt == null);
        var permitted = active.Where(g => false);
        foreach (var group in assignments.GroupBy(a => a.OrganizationId))
        {
            var organization = group.Key;
            var roles = group.Select(a => a.RoleId).Distinct().ToArray();
            permitted = permitted.Concat(active.Where(g => g.OrganizationId == organization && roles.Contains(g.RoleId)));
        }
        // Resolve the current pointer and the complete set of active sources in one read snapshot.
        return await (from f in db.Files
                      join v in db.FileVersions on f.Id equals v.FileId
                      join g in permitted on f.Id equals g.FileId
                      where (versions != null ? versions.Contains(v.Id) : file == null ? f.CurrentVersionId == v.Id : f.Id == file) &&
                            (g.VersionScope == "wholeFile" && g.VersionId == null ||
                             g.VersionScope == "fixed" && g.VersionId == v.Id)
                      orderby f.Id, v.VersionNumber descending, g.Id
                      select new VersionChoice(f.Id, v.Id, f.Name, v.VersionNumber, v.ContentType,
                          f.CurrentVersionId == v.Id, g.Id)).ToListAsync(ct);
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

    public async Task<List<VersionGrant>> ListAsync(Guid file, Guid? version, Guid? organization, string[] purposes,
        Guid? grantId, CancellationToken ct, string? principal = null)
    {
        var rows = Active(await databases.GetDbContextAsync(), file, version, organization)
            .Where(g => purposes.Contains(g.Purpose) &&
                g.Principal == (principal ?? (g.Purpose == "index" ? "index" : "user")));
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

    public async Task<List<VersionGrant>> MatchAsync(Guid file, Guid version, Guid role, Guid? organization,
        string purpose, string principal, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Set<VersionGrant>().AsNoTracking().Where(g => g.FileId == file && g.RevokedAt == null &&
            g.Principal == principal && g.Purpose == purpose && g.RoleId == role && g.OrganizationId == organization &&
            (g.VersionScope == "fixed" && g.VersionId == version ||
             g.VersionScope == "wholeFile" && g.VersionId == null)).ToListAsync(ct);
    }

    public async Task<bool> AllowsAsync(Guid file, Guid version, GrantAssignment assignment, CancellationToken ct)
    {
        var rows = await MatchAsync(file, version, assignment.RoleId, assignment.OrganizationId,
            assignment.Purpose, assignment.Purpose == "index" ? "index" : "user", ct);
        return rows.Any(row => row.Allows(file, version, assignment.Purpose, [assignment]));
    }
}
