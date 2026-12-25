using System.Text.Json;
using Nexus.Iam.Registration;
using Volo.Abp.OpenIddict.Applications;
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

    public async Task<List<BusinessApplication>> ListAsync(int page, CancellationToken ct, string[]? allowed = null)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Applications.AsNoTracking().Where(x => allowed == null || allowed.Contains(x.Code))
            .OrderBy(a => a.Code).Skip((page - 1) * 50).Take(50).ToListAsync(ct);
    }

    public async Task<List<ClientRegistration>> WebClientsAsync(int offset, int count, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var page = await db.Set<OpenIddictApplication>().AsNoTracking()
            .Where(c => !db.Machines.Any(m => m.ClientId == c.ClientId))
            .OrderBy(c => c.ClientId).Skip(offset).Take(count)
            .Select(c => new { c.ClientId, c.DisplayName, c.Properties, c.RedirectUris, c.PostLogoutRedirectUris })
            .ToListAsync(ct);
        return page.Select(c =>
        {
            var data = JsonSerializer.Deserialize<JsonElement>(c.Properties!);
            return new ClientRegistration(c.ClientId!, data.GetProperty("application").GetString()!, c.DisplayName!,
                JsonSerializer.Deserialize<string[]>(c.RedirectUris!)!.Single(),
                JsonSerializer.Deserialize<string[]>(c.PostLogoutRedirectUris!)!.Single(),
                ApplicationManager.Scope, !data.TryGetProperty("enabled", out var enabled) || enabled.GetBoolean());
        }).ToList();
    }

    public async Task SaveAsync(BusinessApplication? current, BusinessApplication updated)
    {
        var db = await databases.GetDbContextAsync();
        if (current == null) db.Applications.Add(updated);
        else db.Entry(current).CurrentValues.SetValues(updated);
    }
}
