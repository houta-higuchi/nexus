namespace Nexus.File.Recognition.Authorization;

// Resolve only for the requested operation. No implicit grant from editing or previewing a draft.
public interface ISchemeVersionAuthorization
{
    Task<SchemeVersionGrant?> ResolveAsync(Guid actor, Guid schemeId, string operation, CancellationToken ct);
}
