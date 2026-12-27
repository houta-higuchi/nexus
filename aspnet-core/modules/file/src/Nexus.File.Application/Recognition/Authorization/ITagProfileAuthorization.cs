namespace Nexus.File.Recognition.Authorization;

// A fresh decision for the current user, application, role and tag. No legacy permission fallback.
public interface ITagProfileAuthorization
{
    Task<TagProfileGrant?> ResolveAsync(Guid actor, Guid tagId, CancellationToken ct);
}
