using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Manifests;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.Iam.EntityFrameworkCore.Manifests;

public sealed class EfCoreManifestRepository : IManifestRepository, ITransientDependency
{
    private readonly IDbContextProvider<IamDbContext> _databases;

    public EfCoreManifestRepository(IDbContextProvider<IamDbContext> databases)
    {
        _databases = databases;
    }

    public async Task<bool> LockApplicationAsync(string application, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        var app = await db.Applications.FromSqlInterpolated(
            $"""SELECT * FROM "Applications" WHERE "Code" = {application} FOR UPDATE""").SingleOrDefaultAsync(ct);
        return app?.Enabled == true;
    }

    public async Task<long> RevisionAsync(string application, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        return await db.PermissionManifests.Where(x => x.Application == application)
            .MaxAsync(x => (long?)x.Revision, ct) ?? 0;
    }

    public async Task<List<PermissionManifest>> CurrentAsync(string application, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        return await db.PermissionManifests.AsNoTracking().Where(x => x.Application == application)
            .GroupBy(x => x.Module).Select(group => group.OrderByDescending(x => x.Revision).First()).ToListAsync(ct);
    }

    public async Task AddAsync(PermissionManifest manifest)
    {
        var db = await _databases.GetDbContextAsync();
        db.PermissionManifests.Add(manifest);
    }

    public async Task<PermissionManifest?> PublishedAsync(string application, string module, string version, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        return await db.PermissionManifests.AsNoTracking().SingleOrDefaultAsync(x =>
            x.Application == application && x.Module == module && x.ModuleVersion == version && !x.Administrative, ct);
    }

    public async Task<PermissionManifest?> AtAsync(string application, string module, long revision, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        return await db.PermissionManifests.AsNoTracking().SingleOrDefaultAsync(x =>
            x.Application == application && x.Module == module && x.Revision == revision, ct);
    }
}
