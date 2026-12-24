using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace Nexus.File.Storage.S3;

public sealed class S3Credentials : ITransientDependency
{
    private const int NonceLength = 12;
    private const int TagLength = 16;
    private const int HeaderLength = NonceLength + TagLength;
    private readonly IConfiguration _settings;

    public S3Credentials(IConfiguration settings)
    {
        _settings = settings;
    }

    private AesGcm Open(string code)
    {
        Span<byte> key = stackalloc byte[32];
        try
        {
            if (_settings["File:StorageKey"] is not { } encoded ||
                !Convert.TryFromBase64String(encoded, key, out var count) || count != key.Length)
                throw new BusinessException(code);
            return new AesGcm(key, TagLength);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private static byte[] Context(StorageInstance instance) =>
        Encoding.UTF8.GetBytes($"Nexus.File:S3:v1:{instance.Id:N}:{instance.BoundLocation}");

    public string Protect(StorageInstance instance, string access, string secret)
    {
        using var cipher = Open(UploadErrorCodes.UploadUnavailable);
        var clear = JsonSerializer.SerializeToUtf8Bytes(new[] { access, secret });
        try
        {
            var data = new byte[HeaderLength + clear.Length];
            var nonce = data.AsSpan(0, NonceLength);
            RandomNumberGenerator.Fill(nonce);
            cipher.Encrypt(nonce, clear, data.AsSpan(HeaderLength), data.AsSpan(NonceLength, TagLength), Context(instance));
            return Convert.ToBase64String(data);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clear);
        }
    }

    public (string Access, string Secret) Read(StorageInstance instance, IConfigurationSection section, string code)
    {
        if (instance.ProtectedCredentials is not { } encoded)
        {
            // 仅兼容原有、由宿主直接提供凭据的配置。
            if (instance.RootSetting.StartsWith("File:Locations:", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(section["AccessKey"]) ||
                string.IsNullOrWhiteSpace(section["SecretKey"]))
                throw new BusinessException(code);
            return (section["AccessKey"]!, section["SecretKey"]!);
        }
        using var cipher = Open(code);
        try
        {
            var data = Convert.FromBase64String(encoded);
            if (data.Length <= HeaderLength) throw new BusinessException(code);
            var clear = new byte[data.Length - HeaderLength];
            try
            {
                cipher.Decrypt(data.AsSpan(0, NonceLength), data.AsSpan(HeaderLength), data.AsSpan(NonceLength, TagLength),
                    clear, Context(instance));
                var pair = JsonSerializer.Deserialize<string[]>(clear);
                if (pair is not { Length: 2 }) throw new BusinessException(code);
                return (pair[0], pair[1]);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(clear);
            }
        }
        catch (Exception error) when (error is CryptographicException or FormatException or JsonException)
        {
            throw new BusinessException(code);
        }
    }
}
