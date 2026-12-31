namespace Nexus.File.Tasks;

// Null means no adapter for this operation and its parameters. An empty grant is a valid empty scope.
public interface IFileBatchGrants
{
    Task<IReadOnlyCollection<Guid>?> ResolveAsync(Guid actor, BatchFilesInput request, CancellationToken ct);
}
