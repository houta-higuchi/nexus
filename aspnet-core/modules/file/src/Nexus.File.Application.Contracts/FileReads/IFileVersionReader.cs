namespace Nexus.File.FileReads;

// Local resolver for the target-side IAM decision. Never exposed by a controller.
public interface IFileVersionReader
{
    Task<Guid> CurrentIdAsync(Guid fileId, CancellationToken ct);
}
