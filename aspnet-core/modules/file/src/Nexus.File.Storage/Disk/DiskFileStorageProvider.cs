using Nexus.File.Storage.Providers;
using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Nexus.File.Errors;
using Nexus.File.Uploads;
using Volo.Abp.Guids;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace Nexus.File.Storage.Disk;

[ExposeServices(typeof(DiskFileStorageProvider))]
public sealed class DiskFileStorageProvider : IStorageBackend, ITransientDependency
{
    private const int BufferSize = 64 * 1024;
    private readonly IConfiguration _configuration;

    private readonly IGuidGenerator _ids;

    public DiskFileStorageProvider(IConfiguration configuration, IGuidGenerator ids)
    {
        _configuration = configuration;
        _ids = ids;
    }

    public Task<(string[] Keys, string? Next)> InventoryAsync(StorageInstance storage, CancellationToken ct)
    {
        const int size = 500;
        var root = Resolve(storage, "blobs");
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        var cursor = storage.InventoryCursor;
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
        IEnumerable<string> Segments(string path) => Directory.EnumerateDirectories(path, "??", options)
            .Where(d => Path.GetFileName(d).Length == 2 && Path.GetFileName(d).All(char.IsAsciiHexDigit))
            .Order(StringComparer.Ordinal);

        // 物理对象按两层十六进制前缀存放。同一叶子内只保留游标后最小的 500 个键。
        if (Directory.Exists(root) && (System.IO.File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0)
        {
            foreach (var folder in Segments(root).SelectMany(Segments))
            {
                ct.ThrowIfCancellationRequested();
                var prefix = $"blobs/{Path.GetFileName(Path.GetDirectoryName(folder))}/{Path.GetFileName(folder)}/";
                if (cursor != null && string.CompareOrdinal(prefix + "~", cursor) < 0) continue;
                foreach (var path in Directory.EnumerateFiles(folder, "*", options))
                {
                    ct.ThrowIfCancellationRequested();
                    var name = Path.GetFileName(path);
                    if (!Guid.TryParseExact(name, "N", out _) || string.CompareOrdinal(prefix + name, cursor) <= 0)
                        continue;
                    keys.Add(prefix + name);
                    if (keys.Count > size) keys.Remove(keys.Max!);
                }
                if (keys.Count == size) break;
            }
        }
        return Task.FromResult((keys.ToArray(), keys.Count == size ? keys.Max : null));
    }

    public async Task InitiateAsync(StorageInstance storage, UploadSession session, CancellationToken ct)
    {
        try
        {
            foreach (var key in new[] { session.ObjectKey, $"parts/{session.Id:N}/part" })
            {
                ct.ThrowIfCancellationRequested();
                var path = Resolve(storage, key);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await using var probe = new FileStream(path + ".probe", FileMode.CreateNew, FileAccess.Write,
                    FileShare.None, 1, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new BusinessException(UploadErrorCodes.DefaultStorageUnavailable, innerException: error);
        }
    }

    // 磁盘没有远端上传句柄，临时对象按会话异步清理。
    public Task AbortAsync(StorageInstance storage, UploadSession session, CancellationToken ct) => Task.CompletedTask;

    public async Task<UploadPart> UploadPartAsync(StorageInstance storage, UploadSession session,
        int number, Stream input, CancellationToken ct)
    {
        var size = session.RequirePart(number);
        var key = $"parts/{session.Id:N}/{number}-{_ids.Create():N}";
        var digest = await WriteAsync(storage, key, input, size, ct);
        return new UploadPart(session.Id, number, size, digest, key);
    }

    public Task<string> CompleteAsync(StorageInstance storage, UploadSession session,
        IReadOnlyList<UploadPart> parts, CancellationToken ct)
    {
        return SaveAsync(storage, session.ObjectKey, async (output, hash, buffer) =>
        {
            using var partHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var part in parts)
            {
                await using var input = new FileStream(Resolve(storage, part.ObjectKey!), FileMode.Open,
                    FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
                await CopyAsync(input, output, part.Size, buffer, hash, partHash, ct);
                if (Convert.ToHexStringLower(partHash.GetHashAndReset()) != part.Sha256)
                    throw new BusinessException(UploadErrorCodes.InvalidUpload);
            }
        }, ct, session.VerifyDigest);
    }

    public Task<Stream> OpenReadAsync(StorageInstance storage, string objectKey, long offset, long count, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            return Task.FromResult<Stream>(new DiskReadStream(Resolve(storage, objectKey), offset, count));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new BusinessException(UploadErrorCodes.UploadUnavailable, innerException: error);
        }
    }

    public Task<string> WriteAsync(StorageInstance storage, string objectKey, Stream input, long size,
        CancellationToken ct) =>
        SaveAsync(storage, objectKey, (output, hash, buffer) =>
            CopyAsync(input, output, size, buffer, hash, null, ct), ct);

    private async Task<string> SaveAsync(StorageInstance storage, string objectKey,
        Func<Stream, IncrementalHash, byte[], Task> write, CancellationToken ct, Action<string>? verify = null)
    {
        var path = Resolve(storage, objectKey);
        var staging = path + $".{_ids.Create():N}.upload";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, BufferSize, FileOptions.Asynchronous))
            {
                await write(output, hash, new byte[BufferSize]);
                await output.FlushAsync(ct);
                output.Flush(flushToDisk: true);
            }
            var digest = Convert.ToHexStringLower(hash.GetHashAndReset());
            verify?.Invoke(digest);
            System.IO.File.Move(staging, path);
            return digest;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new BusinessException(UploadErrorCodes.DefaultStorageUnavailable, innerException: error);
        }
        finally
        {
            if (System.IO.File.Exists(staging)) System.IO.File.Delete(staging);
        }
    }

    public async Task<string?> GetVerifiedDigestAsync(StorageInstance storage, UploadSession session,
        IReadOnlyList<UploadPart> parts, CancellationToken ct)
    {
        try
        {
            await using var input = new FileStream(Resolve(storage, session.ObjectKey), FileMode.Open,
                FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
            return await StoredObjectVerifier.VerifyAsync(input, input.Length, session, parts, ct);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new BusinessException(UploadErrorCodes.UploadUnavailable, innerException: error);
        }
    }

    public Task CleanSessionAsync(StorageInstance storage, UploadSession session, bool keepObject, CancellationToken ct)
    {
        var folder = Resolve(storage, $"parts/{session.Id:N}");
        if (Directory.Exists(folder))
        {
            if ((System.IO.File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) throw new IOException();
            foreach (var part in Directory.EnumerateFiles(folder))
            {
                ct.ThrowIfCancellationRequested();
                System.IO.File.Delete(part);
            }
            Directory.Delete(folder);
        }
        var path = Resolve(storage, session.ObjectKey);
        var parent = Path.GetDirectoryName(path)!;
        if (Directory.Exists(parent))
        {
            foreach (var staging in Directory.EnumerateFiles(parent, $"{session.Id:N}.*.upload"))
                System.IO.File.Delete(staging);
            if (!keepObject) System.IO.File.Delete(path);
        }
        return Task.CompletedTask;
    }

    public Task DeleteAsync(StorageInstance storage, string objectKey, CancellationToken ct)
    {
        try
        {
            ct.ThrowIfCancellationRequested();
            System.IO.File.Delete(Resolve(storage, objectKey));
        }
        catch (DirectoryNotFoundException)
        {
            // 已经回收。
        }
        return Task.CompletedTask;
    }

    internal string GetRoot(StorageInstance storage)
    {
        var root = _configuration[storage.RootSetting];
        if (storage.Provider != "Disk" || string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root) ||
            storage.BoundLocation != null && storage.BoundLocation != Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)))
            throw new BusinessException(UploadErrorCodes.DefaultStorageUnavailable);
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
    }

    private string Resolve(StorageInstance storage, string objectKey)
    {
        var root = GetRoot(storage);
        var path = Path.GetFullPath(objectKey, root);
        var relative = Path.GetRelativePath(root, path);
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
            throw new InvalidDataException();
        return path;
    }

    private static async Task CopyAsync(Stream input, Stream output, long size, byte[] buffer,
        IncrementalHash hash, IncrementalHash? partHash, CancellationToken ct)
    {
        long written = 0;
        int count;
        while ((count = await input.ReadAsync(buffer, ct)) != 0)
        {
            written += count;
            if (written > size) throw new BusinessException(UploadErrorCodes.InvalidUpload);
            hash.AppendData(buffer, 0, count);
            partHash?.AppendData(buffer, 0, count);
            await output.WriteAsync(buffer.AsMemory(0, count), ct);
        }
        if (written != size) throw new BusinessException(UploadErrorCodes.InvalidUpload);
    }
}
