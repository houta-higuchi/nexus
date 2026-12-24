using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace Nexus.File.Storage.Disk;

public sealed class DiskFileStorageProvider : IFileStorageProvider, ITransientDependency
{
    private const int BufferSize = 64 * 1024;
    private readonly IConfiguration _configuration;

    public DiskFileStorageProvider(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public async Task<string> WriteAsync(StorageInstance storage, string objectKey, Stream input, long size,
        CancellationToken ct)
    {
        var path = Resolve(storage, objectKey);
        var staging = path + ".upload";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var digest = await WriteStagingAsync(staging, input, size, ct);
            System.IO.File.Move(staging, path);
            return digest;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new BusinessException(UploadErrorCodes.DefaultStorageUnavailable, innerException: error);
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

    private static async Task<string> WriteStagingAsync(string staging, Stream input, long size, CancellationToken ct)
    {
        await using var output = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            BufferSize, FileOptions.Asynchronous);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[BufferSize];
        long written = 0;
        int count;
        while ((count = await input.ReadAsync(buffer, ct)) != 0)
        {
            written += count;
            if (written > size) throw new InvalidDataException();
            hash.AppendData(buffer, 0, count);
            await output.WriteAsync(buffer.AsMemory(0, count), ct);
        }
        if (written != size) throw new InvalidDataException();
        await output.FlushAsync(ct);
        output.Flush(flushToDisk: true);
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}
