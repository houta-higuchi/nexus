using Nexus.File.Storage.S3;
using Microsoft.Extensions.Configuration;
using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace Nexus.File.Storage.Providers;

public sealed class StorageConfiguration : IStorageConfiguration, ITransientDependency
{
    private readonly S3Credentials _credentials;
    private readonly IMultipartStorageProvider _multipart;
    private readonly IConfiguration _settings;

    public StorageConfiguration(IConfiguration settings, IMultipartStorageProvider multipart, S3Credentials credentials)
    {
        _credentials = credentials;
        _settings = settings;
        _multipart = multipart;
    }

    public StorageInstance Create(Guid id, string? name, string? provider, string? location)
    {
        if (location is not { Length: > 0 and <= 64 } ||
            !location.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new BusinessException(StorageErrorCodes.Invalid);
        var setting = $"File:Locations:{location}";
        if (provider == "S3")
        {
            var target = S3StorageProvider.Location(_settings.GetSection(setting), StorageErrorCodes.Invalid);
            return new StorageInstance(id, name, provider, setting, target);
        }
        setting += ":DiskRoot";
        var root = _settings[setting];
        if (provider != "Disk" || root == null || !Path.IsPathFullyQualified(root))
            throw new BusinessException(StorageErrorCodes.Invalid);
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (_settings["File:DiskRoot"] is { } primary && Path.TrimEndingDirectorySeparator(Path.GetFullPath(primary)) == path)
            throw new BusinessException(StorageErrorCodes.Conflict);
        return new StorageInstance(id, name, provider, setting, path);
    }

    public void SetCredentials(StorageInstance storage, string? access, string? secret)
    {
        if (storage.Provider != "S3" || string.IsNullOrWhiteSpace(access) || string.IsNullOrWhiteSpace(secret) ||
            access.Length > 512 || secret.Length > 512 || access.Any(char.IsControl) || secret.Any(char.IsControl))
            throw new BusinessException(StorageErrorCodes.Invalid);
        storage.BindLocation(S3StorageProvider.Location(_settings.GetSection(storage.RootSetting), StorageErrorCodes.Invalid));
        storage.ReplaceCredentials(_credentials.Protect(storage, access, secret));
    }

    public Task TestConnectionAsync(StorageInstance storage, Guid probe, CancellationToken ct)
    {
        // 复用零字节会话的探测逻辑，S3 创建后立即中止，磁盘使用临时文件。
        var session = Uploads.UploadSession.Multipart(probe, storage.Id, "probe", 0, "{}", null);
        return _multipart.InitiateAsync(storage, session, ct);
    }
}
