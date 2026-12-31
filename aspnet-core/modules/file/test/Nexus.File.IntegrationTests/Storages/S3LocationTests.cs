using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Nexus.File.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.File.IntegrationTests.Storages;

public sealed class S3LocationTests : FileApiTestBase
{
    private const string Root = "/api/file/storages";
    private const string Endpoint = "https://cos.ap-shanghai.myqcloud.com";
    private const string Bucket = "nexus-files-1234567890";

    public S3LocationTests()
    {
    }

    protected override Task ConfigureStorageAsync()
    {
        _environment.Settings["File:StorageKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        return Task.CompletedTask;
    }

    private void Configure(string alias, string? style, string endpoint = Endpoint, string bucket = Bucket,
        string region = "ap-shanghai")
    {
        var location = _environment.Settings.GetSection($"File:Locations:{alias}");
        location["Endpoint"] = endpoint;
        location["Bucket"] = bucket;
        location["Region"] = region;
        location["AddressingStyle"] = style;
    }

    private Task<HttpResponseMessage> RegisterAsync(string location) =>
        _client.PostAsJsonAsync(Root, new
        {
            location, name = location, provider = "S3", accessKey = Guid.NewGuid().ToString("N"), secretKey = Guid.NewGuid().ToString("N")
        });

    [Fact]
    public async Task Legacy_path_targets_remain_available_except_for_reserved_COS_bucketsAsync()
    {
        Login("alice");
        Configure("omitted", null, bucket: "legacy-1234567890");
        Configure("explicit", "Path", "https://cos.ap-guangzhou.myqcloud.com", "legacy-1234567890", "ap-guangzhou");
        await ReadAsync(await RegisterAsync("omitted"));
        await ReadAsync(await RegisterAsync("explicit"));

        Configure("backup", null, bucket: "nexus-backups-1234567890");
        Configure("backupHost", "Path", "https://nexus-backups-1234567890.cos.ap-shanghai.myqcloud.com", "legacy");
        Configure("business", "Path");
        Configure("sandbox", null, bucket: "nexus-files-test-1234567890");
        foreach (var alias in new[] { "backup", "backupHost", "business", "sandbox" })
            await ReadAsync(await RegisterAsync(alias), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Only_approved_locations_with_known_addressing_can_be_registeredAsync()
    {
        Login("alice");
        Configure("wrong", "Unknown");
        Configure("region", "VirtualHost", region: "ap-guangzhou");
        Configure("wrongHost", "VirtualHost", endpoint: "https://cos.ap-guangzhou.myqcloud.com");
        Configure("insecure", "VirtualHost", endpoint: "http://cos.ap-shanghai.myqcloud.com");
        Configure("repeated", "VirtualHost", endpoint: $"https://{Bucket}.cos.ap-shanghai.myqcloud.com");
        Configure("path", "VirtualHost", endpoint: $"{Endpoint}/{Bucket}");
        Configure("shortName", "VirtualHost", bucket: "nexus-files");
        Configure("fallback", "VirtualHost", bucket: "nexus.files-1234567890");
        Configure("backup", "VirtualHost", bucket: "nexus-backups-1234567890");
        Configure("unexpected", "VirtualHost", bucket: "nexus-files-other-1234567890");
        foreach (var alias in new[] { "wrong", "absent", "other:alias", "region", "wrongHost", "insecure",
                     "repeated", "path", "shortName", "fallback", "backup", "unexpected" })
        {
            var error = await ReadAsync(await RegisterAsync(alias), HttpStatusCode.BadRequest);
            Assert.Equal("Nexus.File:InvalidStorage", error.GetProperty("error").GetProperty("code").GetString());
        }
        Configure("remote", "VirtualHost");
        await ReadAsync(await RegisterAsync("remote"));
        Configure("sandbox", "VirtualHost", bucket: "nexus-files-test-1234567890");
        await ReadAsync(await RegisterAsync("sandbox"));

        Configure("legacy", null, "https://storage.example.test", "isolated");
        await ReadAsync(await RegisterAsync("legacy"));
        Configure("alias", "VirtualHost", "https://storage.example.test/", "isolated");
        await ReadAsync(await RegisterAsync("alias"), HttpStatusCode.Conflict);
    }
}
