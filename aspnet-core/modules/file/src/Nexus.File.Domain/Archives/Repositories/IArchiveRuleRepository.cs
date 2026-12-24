namespace Nexus.File.Archives;

public interface IArchiveRuleRepository
{
    Task LockTagsAsync(Guid[] ids, CancellationToken ct);
    Task<ArchiveRule> LockAsync(Guid id, CancellationToken ct);
    Task<ArchiveRule[]> LockReferencesAsync(Guid tagId, CancellationToken ct);
    Task ClearItemsAsync(Guid ruleId, CancellationToken ct);
}
