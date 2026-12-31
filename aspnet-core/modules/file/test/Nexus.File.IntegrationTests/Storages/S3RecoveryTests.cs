using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nexus.File.Errors;
using Nexus.File.IntegrationTests.Fixtures;
using Nexus.File.Storage;
using Nexus.File.Storage.S3;
using Nexus.File.Uploads;
using Volo.Abp;
using Volo.Abp.Guids;
using Xunit;

namespace Nexus.File.IntegrationTests.Storages;

public sealed class S3RecoveryTests
{
    public S3RecoveryTests()
    {
    }

    [Theory]
    [InlineData(404, "NoSuchEndpoint")]
    [InlineData(404, "NoSuchBucket")]
    [InlineData(403, "AccessDenied")]
    [InlineData(400, "RequestTimeout")]
    public async Task Recovery_does_not_start_writing_when_object_lookup_failsAsync(int status, string code)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        await using var server = builder.Build();
        var reads = 0;
        var writes = 0;
        server.Run(async context =>
        {
            if (HttpMethods.IsGet(context.Request.Method))
                Interlocked.Increment(ref reads);
            else
                Interlocked.Increment(ref writes);
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/xml";
            await context.Response.WriteAsync($"<Error><Code>{code}</Code><Message>sensitive-marker</Message></Error>");
        });
        server.Urls.Add("http://127.0.0.1:0");
        await server.StartAsync();
        using var settings = new ConfigurationManager();
        settings["File:S3:Endpoint"] = server.Urls.Single();
        settings["File:S3:Bucket"] = "recovery";
        settings["File:S3:AccessKey"] = Guid.NewGuid().ToString("N");
        settings["File:S3:SecretKey"] = Guid.NewGuid().ToString("N");
        var storage = new StorageInstance(Guid.NewGuid(), "recovery", "S3", "File:S3", server.Urls.Single() + "/recovery");
        var provider = new S3StorageProvider(settings, SimpleGuidGenerator.Instance, new S3Credentials(settings));
        var session = UploadSession.Multipart(Guid.NewGuid(), storage.Id, "empty.bin", 0, "{}", null);
        var error = await Assert.ThrowsAsync<BusinessException>(() => provider.CompleteAsync(storage, session, [], default));
        Assert.True(reads > 0);
        Assert.Equal(0, writes);
        Assert.Equal(UploadErrorCodes.UploadUnavailable, error.Code);
        Assert.DoesNotContain("sensitive-marker", error.ToString());
    }

    private sealed class S3TheoryAttribute : TheoryAttribute
    {
        public S3TheoryAttribute()
        {
            if (!TransferStorage.UsesS3) Skip = "需要 Fixtures/run-s3.sh 的隔离回环桶";
        }
    }

    [S3Theory]
    [Trait("NexusSuite", "IsolatedS3")]
    [InlineData(3)]
    [InlineData(8 * 1024 * 1024 + 1)]
    public async Task Existing_object_survives_a_conditional_put_or_multipart_completionAsync(int size)
    {
        using var settings = new ConfigurationManager();
        TransferStorage.ConfigureLocation(settings.GetSection("File:S3"));
        settings["File:S3:AccessKey"] = Environment.GetEnvironmentVariable("AWS_ACCESS_KEY_ID");
        settings["File:S3:SecretKey"] = Environment.GetEnvironmentVariable("AWS_SECRET_ACCESS_KEY");
        var location = settings["File:S3:Endpoint"] + settings["File:S3:Bucket"];
        var storage = new StorageInstance(Guid.NewGuid(), "recovery", "S3", "File:S3", location);
        var provider = new S3StorageProvider(settings, SimpleGuidGenerator.Instance, new S3Credentials(settings));
        var session = UploadSession.Multipart(Guid.NewGuid(), storage.Id, "part.bin", 3, "{}", null);
        var key = session.ObjectKey;
        Assert.Null(await provider.GetVerifiedDigestAsync(storage, session, [], default));
        using var original = new MemoryStream([1, 2, 3]);
        await provider.WriteAsync(storage, key, original, 3, default);
        try
        {
            using var requests = new S3Requests();
            using var duplicate = new MemoryStream(new byte[size]);
            var error = await Assert.ThrowsAsync<BusinessException>(() =>
                provider.WriteAsync(storage, key, duplicate, size, default));
            Assert.Equal(UploadErrorCodes.DefaultStorageUnavailable, error.Code);
            requests.AssertWriteConflict(key, size > 3);
            await using var stored = await provider.OpenReadAsync(storage, key, 0, 3, default);
            var bytes = new byte[3];
            await stored.ReadExactlyAsync(bytes);
            Assert.Equal(original.ToArray(), bytes);
        }
        finally
        {
            await provider.DeleteAsync(storage, key, default);
        }
    }
}
