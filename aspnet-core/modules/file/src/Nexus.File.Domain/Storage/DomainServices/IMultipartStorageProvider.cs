using Nexus.File.Uploads;

namespace Nexus.File.Storage;

public interface IMultipartStorageProvider
{
    Task InitiateAsync(StorageInstance storage, UploadSession session, CancellationToken ct);

    Task AbortAsync(StorageInstance storage, UploadSession session, CancellationToken ct);

    Task<UploadPart> UploadPartAsync(StorageInstance storage, UploadSession session,
        int number, Stream input, CancellationToken ct);

    Task<string> CompleteAsync(StorageInstance storage, UploadSession session,
        IReadOnlyList<UploadPart> parts, CancellationToken ct);
}
