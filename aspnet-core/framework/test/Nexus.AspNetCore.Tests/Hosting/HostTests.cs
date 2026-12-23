using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Options;
using Nexus.AspNetCore.Hosting;
using Nexus.Integration.TestBase.Fixtures;
using Xunit;

namespace Nexus.AspNetCore.Tests.Hosting;

public sealed class HostTests
{
    public HostTests()
    {
    }

    [Theory]
    [InlineData(63, 'a')]
    [InlineData(64, 'x')]
    [InlineData(0, 'a')]
    public async Task Invalid_peer_fingerprint_stops_startup_without_echoing_the_valueAsync(int length, char digit)
    {
        await using var fixture = new TestEnvironment();
        const string key = "Nexus:Web:TrustedClientCertificateSha256";
        var value = new string(digit, length);
        var app = await NexusApplication.CreateAsync<NexusAspNetCoreTestsModule>(["--" + key + "=" + value], fixture.Settings,
            web => web.UseTestServer());
        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => fixture.StartHostAsync(app));
        Assert.Contains(key, error.Message);
        if (length > 0) Assert.DoesNotContain(value, error.ToString());
    }

    [Theory]
    [InlineData("Development", 200)]
    [InlineData("Production", 404)]
    public async Task Ordinary_api_exposes_liveness_and_limits_documentation_to_developmentAsync(string environment, int expected)
    {
        await using var fixture = new TestEnvironment();
        var app = await NexusApplication.CreateAsync<NexusAspNetCoreTestsModule>(
            ["--environment=" + environment], fixture.Settings, web => web.UseTestServer());
        await fixture.StartHostAsync(app);
        using var client = app.GetTestClient();
        Assert.Equal("Healthy", await client.GetStringAsync("/health"));
        using var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(expected, (int)response.StatusCode);
        if (expected == 200) Assert.Contains("\"openapi\"", await response.Content.ReadAsStringAsync());
    }
}
