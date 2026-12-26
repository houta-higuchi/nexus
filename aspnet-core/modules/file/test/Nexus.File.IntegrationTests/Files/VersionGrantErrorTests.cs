using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.File.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.File.IntegrationTests.Files;

public sealed class VersionGrantErrorTests : FileApiTestBase
{
    public VersionGrantErrorTests()
    {
    }

    [Fact]
    public async Task A_closed_site_and_invalid_subjects_get_only_the_public_error()
    {
        var path = $"/api/file/files/{Guid.NewGuid()}/versions/{Guid.NewGuid()}/grants";
        foreach (var (login, status, code) in new[]
        {
            ("anonymous", HttpStatusCode.Unauthorized, "Subject"),
            ("denied", HttpStatusCode.Forbidden, "Operation"),
            ("alice", HttpStatusCode.Forbidden, "Operation"),
            ("offline", HttpStatusCode.ServiceUnavailable, "Unavailable")
        })
        {
            if (login == "anonymous") _client.DefaultRequestHeaders.Authorization = null;
            else Login(login);
            using var reply = await _client.GetAsync(path);
            Assert.Equal(status, reply.StatusCode);
            Assert.True(reply.Headers.CacheControl?.NoStore);
            var body = await reply.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(2, body.EnumerateObject().Count());
            Assert.Equal(code, body.GetProperty("code").GetString());
            Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("correlationId").GetString()));
        }
    }
}
