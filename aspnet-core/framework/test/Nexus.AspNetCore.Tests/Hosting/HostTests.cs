using Microsoft.AspNetCore.TestHost;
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
    [InlineData("Development", 200)]
    [InlineData("Production", 404)]
    public async Task Ordinary_api_exposes_liveness_and_limits_documentation_to_development(string environment, int expected)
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
