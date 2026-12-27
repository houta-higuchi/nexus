using Nexus.File.Files;

namespace Nexus.File.Tags;

public interface ITagRepository
{
    Task RequireAvailableAsync(Tag tag, CancellationToken ct);
    Task<Tag> LockAsync(Guid id, CancellationToken ct);
    Task<Tag[]> LockNamesAsync(string[] names, CancellationToken ct);
    Task<TagValue[]> ResolveValuesAsync(TagValue[] candidates, bool create, CancellationToken ct);
    Task<(long Total, (Guid ScopeId, Guid FileId)[] Hits)> ScanAsync(
        Guid categoryId, string value, Guid? scopeId, (Guid ScopeId, Guid FileId)[] permitted,
        int offset, int size, CancellationToken ct);
    Task<StoredFile> LockFileAsync(Guid fileId, CancellationToken ct);
    Task<Guid[]?> TransferAsync(Guid source, Guid target, int size, CancellationToken ct);
}
