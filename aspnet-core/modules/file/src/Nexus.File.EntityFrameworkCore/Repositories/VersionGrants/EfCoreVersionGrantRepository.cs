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

    public async Task<bool> ExistsAsync(Guid file, Guid version, bool write, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        // Serialize against version changes and deletion. Never link a grant through a blob or a version number.
        var files = write ? db.Files.FromSqlInterpolated($"""SELECT * FROM "Files" WHERE "Id" = {file} FOR UPDATE""")
            : db.Files.AsNoTracking();
        return await files.AnyAsync(f => f.Id == file &&
            db.FileVersions.Any(v => v.Id == version && v.FileId == f.Id), ct);
    }

    private static IQueryable<VersionGrant> Active(FileDbContext db, Guid file, Guid version, Guid? org) =>
        db.Set<VersionGrant>().Where(g => g.FileId == file && g.VersionId == version &&
            g.OrganizationId == org && g.RevokedAt == null);

    public async Task<List<VersionGrant>> ListAsync(Guid file, Guid version, Guid? organization, string[] purposes,
        Guid? grantId, CancellationToken ct)
    {
        var rows = Active(await databases.GetDbContextAsync(), file, version, organization)
            .Where(g => purposes.Contains(g.Purpose));
        return grantId.HasValue ? await rows.Where(g => g.Id == grantId).ToListAsync(ct) :
            await rows.AsNoTracking().OrderBy(g => g.Id).ToListAsync(ct);
    }

    public async Task<Guid> GrantAsync(VersionGrant candidate, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var id = await Active(db, candidate.FileId, candidate.VersionId, candidate.OrganizationId)
            .Where(g => g.RoleId == candidate.RoleId && g.Purpose == candidate.Purpose)
            .Select(g => (Guid?)g.Id).SingleOrDefaultAsync(ct);
        if (id.HasValue) return id.Value;
        db.Set<VersionGrant>().Add(candidate);
        return candidate.Id;
    }

    public async Task<bool> AllowsAsync(Guid file, Guid version, GrantAssignment assignment, CancellationToken ct)
    {
        var row = await Active(await databases.GetDbContextAsync(), file, version, assignment.OrganizationId)
            .AsNoTracking().SingleOrDefaultAsync(g => g.RoleId == assignment.RoleId && g.Purpose == assignment.Purpose, ct);
        return row != null && row.Allows(file, version, assignment.Purpose, [assignment]);
    }
}
