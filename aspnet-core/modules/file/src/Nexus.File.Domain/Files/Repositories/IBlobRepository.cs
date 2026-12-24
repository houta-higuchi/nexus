namespace Nexus.File.Files;

public interface IBlobRepository
{
    Task RequireReferenceAsync(Guid id, CancellationToken ct);
    Task<Blob> GetOrInsertAsync(Blob candidate, CancellationToken ct);
    Task<bool> ReserveThumbnailAsync(Guid id, CancellationToken ct);
}
