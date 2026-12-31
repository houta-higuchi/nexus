using System.Net;
using System.Security.Cryptography;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Configuration;
using Nexus.File.Errors;
using Nexus.File.Storage.Providers;
using Nexus.File.Uploads;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Data;
using Volo.Abp.Guids;
using UploadPart = Nexus.File.Uploads.UploadPart;

namespace Nexus.File.Storage.S3;

[ExposeServices(typeof(S3StorageProvider))]
public sealed class S3StorageProvider : IStorageBackend, ITransientDependency
{
    private const int ChunkSize = 8 * 1024 * 1024;
    private readonly S3Credentials _credentials;
    private readonly IConfiguration _settings;
    private readonly IGuidGenerator _ids;

    public S3StorageProvider(IConfiguration settings, IGuidGenerator ids, S3Credentials credentials)
    {
        _settings = settings;
        _ids = ids;
        _credentials = credentials;
    }

    private static (Uri Endpoint, string Bucket, string Region, bool ForcePathStyle, string Location)
        Resolve(IConfigurationSection section, string code)
    {
        var bucket = section["Bucket"];
        var region = section["Region"] ?? "us-east-1";
        var forcePathStyle = section["AddressingStyle"] switch
        {
            null or "Path" => true,
            "VirtualHost" => false,
            _ => throw new BusinessException(code)
        };
        if (!Uri.TryCreate(section["Endpoint"], UriKind.Absolute, out var endpoint) ||
            endpoint.Scheme != Uri.UriSchemeHttps && !(endpoint.IsLoopback && endpoint.Scheme == Uri.UriSchemeHttp) ||
            endpoint.UserInfo.Length != 0 || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 ||
            string.IsNullOrWhiteSpace(bucket) || string.IsNullOrWhiteSpace(region))
            throw new BusinessException(code);

        // 虚拟主机式必须使用单个 DNS 标签，避免 SDK 因桶名或端点不兼容退回路径式。
        if (!forcePathStyle && (endpoint.HostNameType != UriHostNameType.Dns || endpoint.AbsolutePath != "/" ||
            endpoint.Host.StartsWith(bucket + ".", StringComparison.OrdinalIgnoreCase) ||
            bucket.Length is < 3 or > 63 || bucket[0] == '-' || bucket[^1] == '-' ||
            bucket.Any(c => !char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c != '-')))
            throw new BusinessException(code);

        // 旧路径式位置可使用其他腾讯云端点。保留桶名不能借路径式或预拼桶域名绕过限制。
        static bool Reserved(string name) =>
            name.Equals("nexus-backups", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("nexus-backups-", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("nexus-files", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("nexus-files-", StringComparison.OrdinalIgnoreCase);

        var host = endpoint.IdnHost.TrimEnd('.');
        if (host.EndsWith(".myqcloud.com", StringComparison.OrdinalIgnoreCase) &&
            (!forcePathStyle || Reserved(bucket) || Reserved(host.Split('.')[0])))
        {
            var suffix = bucket.LastIndexOf('-');
            if (forcePathStyle || endpoint.Host != "cos.ap-shanghai.myqcloud.com" || !endpoint.IsDefaultPort ||
                region != "ap-shanghai" || suffix <= 0 || bucket[..suffix] is not ("nexus-files" or "nexus-files-test") ||
                suffix == bucket.Length - 1 || !bucket[(suffix + 1)..].All(char.IsAsciiDigit))
                throw new BusinessException(code);
        }

        // 寻址方式和签名地域不改变物理位置及其凭据保护上下文。
        return (endpoint, bucket, region, forcePathStyle, endpoint.AbsoluteUri.TrimEnd('/') + "/" + bucket);
    }

    internal static string Location(IConfigurationSection section, string code) => Resolve(section, code).Location;

    internal string GetLocation(StorageInstance storage) =>
        Location(_settings.GetSection(storage.RootSetting), UploadErrorCodes.DefaultStorageUnavailable);

    private async Task<T> ExecuteAsync<T>(StorageInstance storage, Func<AmazonS3Client, string, Task<T>> action,
        CancellationToken ct, string code = UploadErrorCodes.DefaultStorageUnavailable)
    {
        var section = _settings.GetSection(storage.RootSetting);
        var target = Resolve(section, code);
        if (storage.BoundLocation != null && storage.BoundLocation != target.Location)
            throw new BusinessException(code);
        var (access, secret) = _credentials.Read(storage, section, code);
        try
        {
            using var client = new AmazonS3Client(access, secret, new AmazonS3Config
            {
                ServiceURL = target.Endpoint.AbsoluteUri,
                AuthenticationRegion = target.Region,
                ForcePathStyle = target.ForcePathStyle,
                RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
                Timeout = TimeSpan.FromMinutes(2),
                MaxErrorRetry = 1
            });
            return await action(client, target.Bucket);
        }
        catch (Exception error) when (error is AmazonServiceException or AmazonClientException or IOException or
            HttpRequestException or ArgumentException || error is OperationCanceledException && !ct.IsCancellationRequested)
        {
            // 服务端错误和 SDK 异常可能带请求签名或存储地址。
            throw new BusinessException(code);
        }
    }

    public Task<(string[] Keys, string? Next)> InventoryAsync(StorageInstance storage, CancellationToken ct) =>
        ExecuteAsync(storage, async (client, bucket) =>
        {
            var page = await client.ListObjectsV2Async(new ListObjectsV2Request
            {
                BucketName = bucket, Prefix = "blobs/", MaxKeys = 500, ContinuationToken = storage.InventoryCursor
            }, ct);
            return ((page.S3Objects ?? []).Select(o => o.Key).ToArray(), (string?)page.NextContinuationToken);
        }, ct, UploadErrorCodes.UploadUnavailable);

    public Task<string> WriteAsync(StorageInstance storage, string objectKey, Stream input, long size, CancellationToken ct) =>
        ExecuteAsync(storage, async (client, bucket) =>
        {
            var buffer = new byte[Math.Min(size, ChunkSize)];
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var parts = new List<PartETag>();
            string? id = null;
            try
            {
                if (size > ChunkSize)
                    id = (await client.InitiateMultipartUploadAsync(bucket, objectKey, ct)).UploadId;
                var remaining = size;
                do
                {
                    var count = (int)Math.Min(ChunkSize, remaining);
                    await input.ReadExactlyAsync(buffer.AsMemory(0, count), ct);
                    remaining -= count;
                    if (remaining == 0 && await input.ReadAsync(new byte[1], ct) != 0)
                        throw new BusinessException(UploadErrorCodes.InvalidUpload);
                    hash.AppendData(buffer, 0, count);
                    using var stream = new MemoryStream(buffer, 0, count, writable: false);
                    if (id == null)
                    {
                        await client.PutObjectAsync(new PutObjectRequest
                        {
                            BucketName = bucket, Key = objectKey, InputStream = stream,
                            IfNoneMatch = "*", UseChunkEncoding = false
                        }, ct);
                    }
                    else
                    {
                        var result = await client.UploadPartAsync(new UploadPartRequest
                        {
                            BucketName = bucket, Key = objectKey, UploadId = id, PartNumber = parts.Count + 1,
                            InputStream = stream, PartSize = count, UseChunkEncoding = false
                        }, ct);
                        parts.Add(new PartETag(parts.Count + 1, result.ETag));
                    }
                } while (remaining > 0);
                if (id != null)
                {
                    await FinishAsync(client, bucket, objectKey, id, parts, ct);
                    id = null;
                }
                return Convert.ToHexStringLower(hash.GetHashAndReset());
            }
            catch (EndOfStreamException)
            {
                throw new BusinessException(UploadErrorCodes.InvalidUpload);
            }
            finally
            {
                if (id != null) await client.AbortMultipartUploadAsync(bucket, objectKey, id, CancellationToken.None);
            }
        }, ct);

    private static Task FinishAsync(AmazonS3Client client, string bucket, string key, string id,
        List<PartETag> parts, CancellationToken ct) =>
        client.CompleteMultipartUploadAsync(new CompleteMultipartUploadRequest
        {
            BucketName = bucket, Key = key, UploadId = id, PartETags = parts, IfNoneMatch = "*"
        }, ct);

    public Task<string?> GetVerifiedDigestAsync(StorageInstance storage, UploadSession session,
        IReadOnlyList<UploadPart> parts, CancellationToken ct) =>
        ExecuteAsync<string?>(storage, async (client, bucket) =>
        {
            try
            {
                using var response = await client.GetObjectAsync(bucket, session.ObjectKey, ct);
                return await StoredObjectVerifier.VerifyAsync(response.ResponseStream, response.ContentLength,
                    session, parts, ct);
            }
            catch (AmazonS3Exception error) when (error.StatusCode == HttpStatusCode.NotFound && error.ErrorCode == "NoSuchKey")
            {
                return null;
            }
        }, ct, UploadErrorCodes.UploadUnavailable);

    public Task<Stream> OpenReadAsync(StorageInstance storage, string objectKey, long offset, long count, CancellationToken ct) =>
        ExecuteAsync<Stream>(storage, async (client, bucket) =>
        {
            if (count == 0) return Stream.Null;
            var end = checked(offset + count - 1);
            var response = await client.GetObjectAsync(new GetObjectRequest
            {
                BucketName = bucket, Key = objectKey, ByteRange = new ByteRange(offset, end)
            }, ct);
            if (response.HttpStatusCode != HttpStatusCode.PartialContent || response.ContentLength != count ||
                !System.Net.Http.Headers.ContentRangeHeaderValue.TryParse(response.ContentRange, out var range) ||
                range.From != offset || range.To != end)
            {
                response.Dispose();
                throw new BusinessException(UploadErrorCodes.UploadUnavailable);
            }
            return response.ResponseStream;
        }, ct, UploadErrorCodes.UploadUnavailable);

    public async Task CleanSessionAsync(StorageInstance storage, UploadSession session, bool keepObject, CancellationToken ct)
    {
        if (session.Status != "Completed") await AbortAsync(storage, session, ct);
        await ExecuteAsync(storage, async (client, bucket) =>
        {
            // 覆盖数据库登记前中断的候选分片和普通上传遗留的远端分片句柄。
            var prefix = $"parts/{session.Id:N}/";
            var list = new ListObjectsV2Request { BucketName = bucket, Prefix = prefix, MaxKeys = 500 };
            var objectTokens = new HashSet<string>(StringComparer.Ordinal);
            while (true)
            {
                var page = await client.ListObjectsV2Async(list, ct);
                foreach (var item in page.S3Objects ?? [])
                    if (item.Key.StartsWith(prefix, StringComparison.Ordinal))
                        await client.DeleteObjectAsync(bucket, item.Key, ct);
                if (page.IsTruncated == false) break;
                // 未能确认末页且缺少有效游标时，保留会话供下一轮重试。
                if (string.IsNullOrWhiteSpace(page.NextContinuationToken) ||
                    !objectTokens.Add(page.NextContinuationToken))
                    throw new BusinessException(UploadErrorCodes.UploadUnavailable);
                list.ContinuationToken = page.NextContinuationToken;
            }

            foreach (var key in new[] { prefix, session.ObjectKey })
            {
                var uploadMarkers = new HashSet<(string Key, string Id)>();
                var uploads = new ListMultipartUploadsRequest { BucketName = bucket, Prefix = key, MaxUploads = 500 };
                while (true)
                {
                    var page = await client.ListMultipartUploadsAsync(uploads, ct);
                    foreach (var upload in page.MultipartUploads ?? [])
                        if (upload.Key == session.ObjectKey || upload.Key.StartsWith(prefix, StringComparison.Ordinal))
                            await client.AbortMultipartUploadAsync(bucket, upload.Key, upload.UploadId, ct);
                    if (page.IsTruncated == false) break;
                    // 同一键可能有多个未完成上传，单独按键翻页会漏掉该键的其他上传。
                    if (string.IsNullOrWhiteSpace(page.NextKeyMarker) || string.IsNullOrWhiteSpace(page.NextUploadIdMarker) ||
                        !uploadMarkers.Add((page.NextKeyMarker, page.NextUploadIdMarker)))
                        throw new BusinessException(UploadErrorCodes.UploadUnavailable);
                    uploads.KeyMarker = page.NextKeyMarker;
                    uploads.UploadIdMarker = page.NextUploadIdMarker;
                }
            }
            if (!keepObject) await client.DeleteObjectAsync(bucket, session.ObjectKey, ct);
            return true;
        }, ct, UploadErrorCodes.UploadUnavailable);
    }

    public async Task DeleteAsync(StorageInstance storage, string objectKey, CancellationToken ct)
    {
        try
        {
            await ExecuteAsync(storage, (client, bucket) =>
                client.DeleteObjectAsync(bucket, objectKey, ct), ct);
        }
        catch (BusinessException)
        {
            throw new IOException("Unable to remove storage object.");
        }
    }

    private const string MultipartId = "StorageMultipartId";

    public async Task InitiateAsync(StorageInstance storage, UploadSession session, CancellationToken ct)
    {
        var id = await ExecuteAsync(storage, async (client, bucket) =>
        {
            var upload = await client.InitiateMultipartUploadAsync(bucket, session.ObjectKey, ct);
            if (session.FileSize != 0) return upload.UploadId;
            await client.AbortMultipartUploadAsync(bucket, session.ObjectKey, upload.UploadId, ct);
            return null;
        }, ct);
        if (id != null) session.SetProperty(MultipartId, id);
    }

    public async Task AbortAsync(StorageInstance storage, UploadSession session, CancellationToken ct)
    {
        if (session.GetProperty<string>(MultipartId) is not { } id) return;
        await ExecuteAsync(storage, async (client, bucket) =>
        {
            try
            {
                await client.AbortMultipartUploadAsync(bucket, session.ObjectKey, id, ct);
            }
            catch (AmazonS3Exception error) when (error.ErrorCode == "NoSuchUpload")
            {
                // 已合并或已中止，保留完整对象供引用检查。
            }
            return true;
        }, ct, UploadErrorCodes.UploadUnavailable);
    }

    public async Task<UploadPart> UploadPartAsync(StorageInstance storage, UploadSession session, int number,
        Stream input, CancellationToken ct)
    {
        // 同编号并发写不能直接覆盖服务端分片。先写独立候选对象，合并时只复制已登记的那份。
        var size = session.RequirePart(number);
        var key = $"parts/{session.Id:N}/{number}-{_ids.Create():N}";
        var digest = await WriteAsync(storage, key, input, size, ct);
        return new UploadPart(session.Id, number, size, digest, key);
    }

    public async Task<string> CompleteAsync(StorageInstance storage, UploadSession session,
        IReadOnlyList<UploadPart> parts, CancellationToken ct)
    {
        var existing = await GetVerifiedDigestAsync(storage, session, parts, ct);
        if (existing != null) return existing;
        if (session.FileSize == 0)
        {
            var digest = await WriteAsync(storage, session.ObjectKey, Stream.Null, 0, ct);
            session.VerifyDigest(digest);
            return digest;
        }

        var id = session.GetProperty<string>(MultipartId) ?? throw new BusinessException(UploadErrorCodes.InvalidUpload);
        await ExecuteAsync(storage, async (client, bucket) =>
        {
            var copied = new List<PartETag>();
            foreach (var part in parts)
            {
                var result = await client.CopyPartAsync(new CopyPartRequest
                {
                    SourceBucket = bucket, SourceKey = part.ObjectKey,
                    DestinationBucket = bucket, DestinationKey = session.ObjectKey,
                    UploadId = id, PartNumber = part.PartNumber
                }, ct);
                copied.Add(new PartETag(part.PartNumber, result.ETag));
            }
            await FinishAsync(client, bucket, session.ObjectKey, id, copied, ct);
            return true;
        }, ct, UploadErrorCodes.UploadUnavailable);
        return await GetVerifiedDigestAsync(storage, session, parts, ct)
            ?? throw new BusinessException(UploadErrorCodes.UploadUnavailable);
    }
}
