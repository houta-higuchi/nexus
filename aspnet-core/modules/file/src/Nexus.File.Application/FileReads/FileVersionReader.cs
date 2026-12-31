using Nexus.File.Errors;
using System.Text;
using Nexus.File.VersionGrants;
using Nexus.File.Files;
using Nexus.File.Storage;
using Volo.Abp.Content;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;

namespace Nexus.File.FileReads;

// Only used after the application service has checked the actual version and purpose.
public sealed class FileVersionReader : IFileVersionReader, ITransientDependency
{
    private readonly VersionManager manager;
    private readonly PdfPageRenderer pages;
    private readonly IRepository<Blob, Guid> blobs;
    private readonly IRepository<StorageInstance, Guid> storage;
    private readonly IFileStorageProvider provider;

    public FileVersionReader(VersionManager manager, IRepository<Blob, Guid> blobs,
        IRepository<StorageInstance, Guid> storage, IFileStorageProvider provider, PdfPageRenderer pages)
    {
        this.manager = manager;
        this.blobs = blobs;
        this.storage = storage;
        this.provider = provider;
        this.pages = pages;
    }

    public async Task<Guid> CurrentIdAsync(Guid fileId, CancellationToken ct) =>
        (await manager.RequireFileAsync(fileId, ct)).CurrentVersionId;

    public async Task<FileMetadataDto> MetadataAsync(Guid fileId, Guid versionId, CancellationToken ct)
    {
        var file = await manager.RequireFileAsync(fileId, ct);
        var version = await manager.RequireVersionAsync(file, versionId, ct);
        return new FileMetadataDto(file.Id, version.Id, file.Name, version.VersionNumber, version.ContentType);
    }

    public async Task<byte[]> PageAsync(Guid fileId, Guid versionId, int page, CancellationToken ct)
    {
        if (page is < 1 or > 128) throw new VersionGrantFailure(VersionGrantErrorCodes.Invalid);
        var metadata = await MetadataAsync(fileId, versionId, ct);
        if (metadata.Type != "application/pdf") throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
        using var content = await OpenAsync(fileId, versionId, ct);
        if (content.ContentLength is not (>= 1 and <= 16 * 1024 * 1024)) throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
        return await pages.RenderAsync(content.GetStream(), page, ct);
    }

    public async Task<PreviewLinesDto> LinesAsync(Guid fileId, Guid versionId, LineRangeInput range, CancellationToken ct)
    {
        if (range.First < 1 || range.Last < range.First || range.Last - range.First >= 100)
            throw new VersionGrantFailure(VersionGrantErrorCodes.Invalid);
        var metadata = await MetadataAsync(fileId, versionId, ct);
        if (metadata.Type is not ("text/plain" or "text/markdown")) throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
        using var content = await OpenAsync(fileId, versionId, ct);
        if (content.ContentLength is not (>= 1 and <= 1_048_576)) throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
        var bytes = new byte[content.ContentLength.Value];
        await content.GetStream().ReadExactlyAsync(bytes, ct);
        // Same UTF-8 BOM and CR/LF rules as the Knowledge parser. No replacement characters on decode failure.
        var offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? 3 : 0;
        string text;
        try
        {
            text = new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset);
        }
        catch (DecoderFallbackException)
        {
            throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
        }
        if (text.Length == 0 || text.Contains('\0')) throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
        var lines = new List<string>();
        var total = 0;
        var start = 0;
        for (var line = 1; line <= range.Last; line++)
        {
            if (start > text.Length) throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
            var n = text.AsSpan(start).IndexOfAny('\r', '\n');
            var end = n < 0 ? text.Length : start + n;
            if (line >= range.First)
            {
                total += Encoding.UTF8.GetByteCount(text.AsSpan(start, end - start));
                if (total > 65536) throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
                lines.Add(text[start..end]);
            }
            start = end + 1;
            if (start < text.Length && text[end] == '\r' && text[start] == '\n') start++;
        }
        return new PreviewLinesDto(range.First, lines.ToArray());
    }

    public async Task<IRemoteStreamContent> OpenAsync(Guid fileId, Guid versionId, CancellationToken ct, bool attachment = false)
    {
        var file = await manager.RequireFileAsync(fileId, ct);
        var version = await manager.RequireVersionAsync(file, versionId, ct);
        var blob = await blobs.GetAsync(version.BlobId, cancellationToken: ct);
        var instance = await storage.GetAsync(blob.StorageId, cancellationToken: ct);
        instance.RequireReadable();
        if (attachment && (string.IsNullOrWhiteSpace(file.Name) || file.Name is "." or ".." ||
            file.Name.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format ||
                "\\/:*?\"<>|".Contains(c)))) throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
        var stream = await provider.OpenReadAsync(instance, blob.ObjectKey, 0, blob.FileSize, ct);
        return new RemoteStreamContent(stream, attachment ? file.Name : null, "application/octet-stream", blob.FileSize);
    }
}
