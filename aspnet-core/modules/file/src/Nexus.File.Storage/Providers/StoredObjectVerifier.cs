using System.Security.Cryptography;
using Nexus.File.Errors;
using Nexus.File.Uploads;
using Volo.Abp;

namespace Nexus.File.Storage.Providers;

internal static class StoredObjectVerifier
{
    private const int BufferSize = 64 * 1024;

    public static async Task<string> VerifyAsync(Stream input, long length, UploadSession session,
        IReadOnlyList<UploadPart> parts, CancellationToken ct)
    {
        if (length != session.FileSize) throw new BusinessException(UploadErrorCodes.InvalidUpload);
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
        if (parts.Sum(p => p.Size) != length) throw new BusinessException(UploadErrorCodes.InvalidUpload);
        return Convert.ToHexStringLower(full.GetHashAndReset());
    }
}
