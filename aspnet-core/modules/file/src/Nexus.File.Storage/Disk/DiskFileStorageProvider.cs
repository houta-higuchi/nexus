using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Nexus.File.Errors;
using Nexus.File.Uploads;
using Volo.Abp.Guids;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace Nexus.File.Storage.Disk;

[ExposeServices(typeof(IFileStorageProvider), typeof(IMultipartStorageProvider))]
public sealed class DiskFileStorageProvider : IFileStorageProvider, IMultipartStorageProvider, ITransientDependency
{
    private const int BufferSize = 64 * 1024;
    private readonly IConfiguration _configuration;

    private readonly IGuidGenerator _ids;

    public DiskFileStorageProvider(IConfiguration configuration, IGuidGenerator ids)
    {
        _configuration = configuration;
        _ids = ids;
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
            if (input.Length != session.FileSize) throw new BusinessException(UploadErrorCodes.InvalidUpload);
            if (session.ExpectedSha256 != null || session.MergedSha256 != null)
            {
                var digest = Convert.ToHexStringLower(await SHA256.HashDataAsync(input, ct));
                session.VerifyDigest(digest);
                return digest;
            }

            // 未提供完整摘要时，以已登记的各片长度和摘要核实完整对象，不依赖暂存文件。
            if (parts.Count != session.PartCount) throw new BusinessException(UploadErrorCodes.InvalidUpload);
            using var full = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var partHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[BufferSize];
            foreach (var part in parts)
            {
                for (var remaining = part.Size; remaining > 0;)
                {
                    var count = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(remaining, BufferSize)), ct);
                    if (count == 0) throw new BusinessException(UploadErrorCodes.InvalidUpload);
                    full.AppendData(buffer, 0, count);
                    partHash.AppendData(buffer, 0, count);
                    remaining -= count;
                }
                if (Convert.ToHexStringLower(partHash.GetHashAndReset()) != part.Sha256)
                    throw new BusinessException(UploadErrorCodes.InvalidUpload);
            }
            if (input.Position != session.FileSize) throw new BusinessException(UploadErrorCodes.InvalidUpload);
            return Convert.ToHexStringLower(full.GetHashAndReset());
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

    public Task DeleteAsync(StorageInstance storage, string objectKey)
    {
        System.IO.File.Delete(Resolve(storage, objectKey));
        return Task.CompletedTask;
    }

    private string Resolve(StorageInstance storage, string objectKey)
    {
        var root = _configuration[storage.RootSetting];
        if (storage.Provider != "Disk" || string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root))
            throw new BusinessException(UploadErrorCodes.DefaultStorageUnavailable);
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
