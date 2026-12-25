namespace Nexus.File.Permissions;

// Only the trusted HTTP adapter can supply the current invocation's entry.
public interface IFileEntry
{
    Guid? GetActor();
    string? GetOperation();
    IReadOnlyCollection<Guid>? GetFileIds();
}
