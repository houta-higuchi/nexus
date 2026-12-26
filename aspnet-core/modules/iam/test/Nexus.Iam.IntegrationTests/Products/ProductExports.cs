using System.Collections.Concurrent;
using Volo.Abp.Authorization;
using Coverage = Nexus.Application.Authorization.ExportScope<(string Name, uint Version)>;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductExports
{
    private readonly ConcurrentDictionary<Guid, (Guid Actor, ProductExport File, Coverage Scope)> files =
        new ConcurrentDictionary<Guid, (Guid, ProductExport, Coverage)>();

    public ProductExports()
    {
    }

    internal void Save(Guid id, Guid actor, ProductExport file, Coverage scope)
    {
        if (!files.TryAdd(id, (actor, file, scope))) throw new InvalidOperationException();
    }

    internal async Task<ProductExport> DownloadAsync(Guid id, Guid? actor, Func<string[], Task<Coverage>> current)
    {
        if (!files.TryGetValue(id, out var stored) || stored.Actor != actor ||
            !(await current(stored.File.Fields)).Covers(stored.Scope))
            throw new AbpAuthorizationException();
        return stored.File;
    }
}
