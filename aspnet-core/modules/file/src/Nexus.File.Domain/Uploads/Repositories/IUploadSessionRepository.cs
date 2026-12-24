namespace Nexus.File.Uploads;

public interface IUploadSessionRepository
{
    Task LockRequestAsync(string key, CancellationToken ct);

    Task<UploadSession> LockAsync(Guid uploadId, CancellationToken ct);
}
