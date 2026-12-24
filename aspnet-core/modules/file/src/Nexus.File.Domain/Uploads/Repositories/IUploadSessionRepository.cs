namespace Nexus.File.Uploads;

public interface IUploadSessionRepository
{
    Task<UploadSession> LockAsync(Guid uploadId, CancellationToken ct);
}
