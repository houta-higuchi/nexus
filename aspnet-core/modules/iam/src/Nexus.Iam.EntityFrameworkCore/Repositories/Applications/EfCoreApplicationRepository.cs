using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Applications;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;

namespace Nexus.Iam.EntityFrameworkCore.Applications;

public sealed class EfCoreApplicationRepository : IApplicationRepository, ITransientDependency
{
    private readonly IDbContextProvider<IamDbContext> databases;

    public EfCoreApplicationRepository(IDbContextProvider<IamDbContext> databases)
    {
        this.databases = databases;
    }

    public async Task<BusinessApplication?> FindAsync(string? code, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Applications.FindAsync([code], ct);
    }

    public async Task<List<BusinessApplication>> ListAsync(int page, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Applications.AsNoTracking().OrderBy(a => a.Code).Skip((page - 1) * 50).Take(50).ToListAsync(ct);
    }

    public async Task SaveAsync(BusinessApplication? current, BusinessApplication updated)
    {
        var db = await databases.GetDbContextAsync();
        if (current == null) db.Applications.Add(updated);
        else db.Entry(current).CurrentValues.SetValues(updated);
    }
}
