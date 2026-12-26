namespace Nexus.File.Permissions;

// IDs must be explicitly granted for this operation and immutable for the lifetime of the file.
public interface IFileReadGrants
{
    Task<IReadOnlyCollection<Guid>?> ResolveAsync(Guid actor, string operation, CancellationToken ct);
}
