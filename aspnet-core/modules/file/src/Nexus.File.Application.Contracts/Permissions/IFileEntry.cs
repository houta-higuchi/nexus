namespace Nexus.File.Permissions;

// Only the trusted HTTP adapter can supply the current invocation's entry.
public interface IFileEntry
{
    const string LegacyTaskList = "File.FileTask.LegacyList";

    Guid? GetActor();
    string? GetOperation();
    IReadOnlyCollection<Guid>? GetFileIds();
}
