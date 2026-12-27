namespace Nexus.File.Recognition.Authorization;

internal sealed class ClosedTagProfileAuthorization : ITagProfileAuthorization
{
    public ClosedTagProfileAuthorization()
    {
    }

    public Task<TagProfileGrant?> ResolveAsync(Guid actor, Guid tagId, CancellationToken ct)
    {
        return Task.FromResult<TagProfileGrant?>(null);
    }
}
