namespace Nexus.File.Recognition.Authorization;

internal sealed class ClosedSchemeVersionAuthorization : ISchemeVersionAuthorization
{
    public ClosedSchemeVersionAuthorization()
    {
    }

    public Task<SchemeVersionGrant?> ResolveAsync(Guid actor, Guid schemeId, string operation, CancellationToken ct)
    {
        return Task.FromResult<SchemeVersionGrant?>(null);
    }
}
