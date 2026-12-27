namespace Nexus.File.Recognition.Authorization;

// A fresh decision for the current user, application, role and scheme. No legacy permission fallback.
public interface ISchemeDraftAuthorization
{
    Task<SchemeDraftGrant?> ResolveAsync(Guid actor, Guid schemeId, CancellationToken ct);
}
