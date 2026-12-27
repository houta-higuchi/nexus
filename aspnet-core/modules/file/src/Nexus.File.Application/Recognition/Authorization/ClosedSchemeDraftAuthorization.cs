namespace Nexus.File.Recognition.Authorization;

internal sealed class ClosedSchemeDraftAuthorization : ISchemeDraftAuthorization
{
    public ClosedSchemeDraftAuthorization()
    {
    }

    public Task<SchemeDraftGrant?> ResolveAsync(Guid actor, Guid schemeId, CancellationToken ct)
    {
        return Task.FromResult<SchemeDraftGrant?>(null);
    }
}
