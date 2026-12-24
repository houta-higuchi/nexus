namespace Nexus.File.Files;

public interface IBlobRepository
{
    Task<Blob> GetOrInsertAsync(Blob candidate, CancellationToken ct);
}
