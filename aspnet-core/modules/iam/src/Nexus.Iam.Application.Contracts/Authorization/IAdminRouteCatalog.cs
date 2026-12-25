namespace Nexus.Iam.Authorization;

public interface IAdminRouteCatalog
{
    Task<long> RevisionAsync(CancellationToken ct);
}
