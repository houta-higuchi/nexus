using Nexus.File.Uploads;

namespace Nexus.File.Files;

public interface ICleanupRepository
{
    Task ScheduleAsync(TimeSpan interval, CancellationToken ct);
    Task<Blob[]> ClaimBlobsAsync(Guid storageId, DateTime cutoff, CancellationToken ct);
    Task RemoveBlobAsync(Guid id, CancellationToken ct);
    Task<UploadSession[]> ClaimSessionsAsync(Guid storageId, DateTime now, UploadRetention retention, CancellationToken ct);
    Task<HashSet<Guid>> ProtectedSessionsAsync(Guid[] ids, CancellationToken ct);
    Task FinishSessionAsync(Guid id, CancellationToken ct);
    Task<string[]> CheckInventoryAsync(Guid storageId, string[] keys, string? next, CancellationToken ct);
    Task PruneAsync(DateTime now, FileRetention policy, CancellationToken ct);
}
