using Nexus.File.Tags;
using Nexus.File.Directories;
using Nexus.File.Files;
using Nexus.File.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Guids;

namespace Nexus.File.Uploads;

public class UploadPublisher : DomainService
{
    private readonly FileTagManager _tags;
    private readonly IFileDirectoryRepository _locations;
    private readonly VersionManager _manager;
    private readonly IGuidGenerator _ids;
    private readonly IBlobRepository _blobs;
    private readonly IRepository<StoredFile, Guid> _files;
    private readonly IRepository<FileVersion, Guid> _versions;
    private readonly IRepository<FileTask, Guid> _tasks;

    public UploadPublisher(IGuidGenerator ids, IBlobRepository blobs, IRepository<StoredFile, Guid> files,
        IRepository<FileVersion, Guid> versions, IRepository<FileTask, Guid> tasks, VersionManager manager,
        IFileDirectoryRepository locations, FileTagManager tags)
    {
        _tags = tags;
        _manager = manager;
        _locations = locations;
        _ids = ids;
        _blobs = blobs;
        _files = files;
        _versions = versions;
        _tasks = tasks;
    }

    private async Task<Blob> RegisterBlobAsync(UploadSession session, CancellationToken ct)
    {
        var candidate = new Blob(_ids.Create(), session.StorageId, session.ObjectKey, session.MergedSha256!, session.FileSize);
        var blob = await _blobs.GetOrInsertAsync(candidate, ct);
        if (BlobThumbnail.Supports(Path.GetExtension(session.OriginalFileName)) &&
            await _blobs.ReserveThumbnailAsync(blob.Id, ct))
            await _tasks.InsertAsync(new FileTask(_ids.Create(), blob.Id, FileTaskGroup.Thumbnail), cancellationToken: ct);
        return blob;
    }

    public virtual async Task<(StoredFile File, FileTask? Task, Blob Blob)> AppendVersionAsync(UploadSession session,
        Guid fileId, int baseVersion, string? description, CancellationToken ct)
    {
        var blob = await RegisterBlobAsync(session, ct);
        var target = await _manager.RequireFileAsync(fileId, ct);
        var appended = await _manager.AppendAsync(target, baseVersion, blob.Id,
            session.OriginalFileName, session.ContentType, description, ct);
        session.Complete(appended.Id);
        return (target, null, blob);
    }

    public virtual async Task<(StoredFile File, FileTask? Task, Blob Blob)> CreateFileAsync(UploadSession session,
        (string Name, string? Value)[] tags, Guid? directoryId, string name, string? description, string properties,
        CancellationToken ct)
    {
        var blob = await RegisterBlobAsync(session, ct);
        var file = new StoredFile(_ids.Create(), name, description, properties, _ids.Create());
        var version = new FileVersion(file, blob.Id, session.OriginalFileName, session.ContentType);
        var task = new FileTask(_ids.Create(), file.Id);
        await _tags.AssignAsync(file, tags, ct);
        await _files.InsertAsync(file, autoSave: directoryId.HasValue, cancellationToken: ct);
        if (directoryId.HasValue)
            await _locations.SetSourceAsync(file.Id, directoryId.Value, null, true, ct);
        await _versions.InsertAsync(version, cancellationToken: ct);
        await _tasks.InsertAsync(task, cancellationToken: ct);
        session.Complete(version.Id);
        return (file, task, blob);
    }
}
