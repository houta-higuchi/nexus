using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Guids;

namespace Nexus.File.Files;

public class VersionManager : DomainService
{
    private readonly IGuidGenerator _ids;
    private readonly IRepository<StoredFile, Guid> _files;
    private readonly IRepository<FileVersion, Guid> _versions;
    private readonly IBlobRepository _blobs;

    public VersionManager(IBlobRepository blobs, IGuidGenerator ids,
        IRepository<StoredFile, Guid> files, IRepository<FileVersion, Guid> versions)
    {
        _blobs = blobs;
        _ids = ids;
        _files = files;
        _versions = versions;
    }

    public virtual async Task<StoredFile> RequireFileAsync(Guid fileId, CancellationToken ct) =>
        await _files.FindAsync(fileId, cancellationToken: ct) ?? throw new BusinessException(UploadErrorCodes.FileMissing);

    public virtual async Task<FileVersion> RequireVersionAsync(StoredFile file, Guid versionId, CancellationToken ct) =>
        await _versions.FindAsync(v => v.FileId == file.Id && v.Id == versionId, cancellationToken: ct)
        ?? throw new BusinessException(UploadErrorCodes.FileMissing);

    public virtual async Task<FileVersion> AppendAsync(StoredFile file, int baseVersion, Guid blobId,
        string originalName, string contentType, string? description, CancellationToken ct)
    {
        file.Append(_ids.Create(), baseVersion);
        try
        {
            // 先用并发戳更新当前指针，竞争失败方在插入同号版本之前退出。两项写入同事务提交。
            await _files.UpdateAsync(file, autoSave: true, cancellationToken: ct);
        }
        catch (AbpDbConcurrencyException error)
        {
            throw new BusinessException(UploadErrorCodes.VersionConflict, innerException: error);
        }
        var version = new FileVersion(file, blobId, originalName, contentType, description);
        return await _versions.InsertAsync(version, cancellationToken: ct);
    }

    public virtual async Task<StoredFile> CopyAsync(Guid fileId, CancellationToken ct)
    {
        var source = await RequireFileAsync(fileId, ct);
        var current = await RequireVersionAsync(source, source.CurrentVersionId, ct);
        await _blobs.RequireReferenceAsync(current.BlobId, ct);
        var copy = new StoredFile(_ids.Create(), source.Name, source.Description, source.Properties, _ids.Create());
        var version = new FileVersion(copy, current.BlobId, current.OriginalFileName, current.ContentType);
        await _files.InsertAsync(copy, cancellationToken: ct);
        await _versions.InsertAsync(version, autoSave: true, cancellationToken: ct);
        return copy;
    }
}
