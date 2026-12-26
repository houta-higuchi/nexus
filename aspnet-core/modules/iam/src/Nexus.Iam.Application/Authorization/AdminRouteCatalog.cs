using Nexus.Iam.Manifests;
using Volo.Abp.DependencyInjection;

namespace Nexus.Iam.Authorization;

public sealed class AdminRouteCatalog : IAdminRouteCatalog, ITransientDependency
{
    private readonly IManifestRepository manifests;

    public AdminRouteCatalog(IManifestRepository manifests)
    {
        this.manifests = manifests;
    }

    public Task<long> RevisionAsync(CancellationToken ct) => manifests.RevisionAsync("IAM", ct);
}
