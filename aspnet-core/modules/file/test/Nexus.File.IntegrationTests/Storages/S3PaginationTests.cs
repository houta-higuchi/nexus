using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nexus.File.Errors;
using Nexus.File.Storage;
using Nexus.File.Storage.S3;
using Nexus.File.Uploads;
using Volo.Abp;
using Volo.Abp.Guids;
using Xunit;

namespace Nexus.File.IntegrationTests.Storages;

public sealed class S3PaginationTests
{
    public S3PaginationTests()
    {
    }

    [Theory]
    [InlineData("objects-cycle")]
    [InlineData("uploads-cycle")]
    [InlineData("missing-upload-marker")]
    [InlineData("same-key")]
    public async Task Cleanup_requires_complete_non_repeating_cursorsAsync(string scenario)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        await using var server = builder.Build();
        var aborted = new List<string>();
        var page = 0;
        server.Run(async context =>
        {
            var request = context.Request;
            if (HttpMethods.IsDelete(request.Method))
            {
                aborted.Add(request.Query["uploadId"].ToString());
                context.Response.StatusCode = 204;
                return;
            }
            context.Response.ContentType = "application/xml";
            var uploads = request.Query.ContainsKey("uploads");
            var root = uploads ? "ListMultipartUploadsResult" : "ListBucketResult";
            var prefix = request.Query["prefix"].ToString();
            var payload = "";
            var truncated = false;
            if (uploads == (scenario != "objects-cycle") && prefix.StartsWith("parts/", StringComparison.Ordinal))
            {
                var key = prefix + "candidate";
                page++;
                // 异常序列最后返回空页，避免旧实现无限循环。
                var marker = page == 2 ? "B" : "A";
                truncated = page <= (scenario == "missing-upload-marker" ? 1 : scenario == "same-key" ? 2 : 3);
                if (truncated)
                {
                    payload = uploads ? $"<NextKeyMarker>{key}</NextKeyMarker>" :
                        $"<NextContinuationToken>{marker}</NextContinuationToken>";
                    if (uploads && scenario != "missing-upload-marker")
                        payload += $"<NextUploadIdMarker>{marker}</NextUploadIdMarker>";
                }
                if (scenario == "same-key" && (page == 1 || request.Query["key-marker"] == key &&
                        request.Query["upload-id-marker"] == (page == 2 ? "A" : "B")))
                    payload += $"<Upload><Key>{key}</Key><UploadId>{(page == 3 ? "C" : marker)}</UploadId></Upload>";
            }
            await context.Response.WriteAsync($"<{root}><IsTruncated>{(truncated ? "true" : "false")}</IsTruncated>{payload}</{root}>");
        });
        server.Urls.Add("http://127.0.0.1:0");
        await server.StartAsync();
        using var settings = new ConfigurationManager();
        settings["File:S3:Endpoint"] = server.Urls.Single();
        settings["File:S3:Bucket"] = "cleanup";
        settings["File:S3:AccessKey"] = Guid.NewGuid().ToString("N");
        settings["File:S3:SecretKey"] = Guid.NewGuid().ToString("N");
        var storage = new StorageInstance(Guid.NewGuid(), "cleanup", "S3", "File:S3", server.Urls.Single() + "/cleanup");
        var provider = new S3StorageProvider(settings, SimpleGuidGenerator.Instance, new S3Credentials(settings));
        var session = UploadSession.Multipart(Guid.NewGuid(), storage.Id, "part.bin", 3, "{}", null);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var cleanup = provider.CleanSessionAsync(storage, session, true, timeout.Token);
        if (scenario == "same-key")
        {
            await cleanup;
            Assert.Equal(["A", "B", "C"], aborted);
            return;
        }
        var error = await Assert.ThrowsAsync<BusinessException>(() => cleanup);
        Assert.Equal(UploadErrorCodes.UploadUnavailable, error.Code);
        Assert.Equal(scenario == "missing-upload-marker" ? 1 : 3, page);
    }
}
