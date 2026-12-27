namespace Nexus.File.Recognition;

public interface ISchemeDraftRepository
{
    Task LockAsync(Guid schemeId, CancellationToken ct);
}
