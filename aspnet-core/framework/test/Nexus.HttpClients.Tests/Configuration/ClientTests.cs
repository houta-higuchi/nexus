using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Nexus.HttpClients.Configuration;
using Xunit;

namespace Nexus.HttpClients.Tests.Configuration;

public sealed class ClientTests
{
    public ClientTests()
    {
    }

    [Fact]
    public void Configuration_overrides_only_the_named_timeout()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationManager();
        configuration["Nexus:HttpClients:Issuer:Timeout"] = "00:00:07";
        services.AddSingleton<IConfiguration>(configuration);
        services.AddNexusHttpClient("Issuer", TimeSpan.FromSeconds(10));
        services.AddNexusHttpClient("logout", TimeSpan.FromSeconds(4));
        using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<IHttpClientFactory>();
        using HttpClient issuer = factory.CreateClient("Issuer");
        using var logout = factory.CreateClient("logout");
        Assert.Equal(TimeSpan.FromSeconds(7), issuer.Timeout);
        Assert.Equal(TimeSpan.FromSeconds(4), logout.Timeout);
    }

    [Theory]
    [InlineData("00:00:00")]
    [InlineData("-00:00:01")]
    [InlineData("30.00:00:00")]
    public async Task Invalid_named_timeout_prevents_startupAsync(string value)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration["Nexus:HttpClients:Issuer:Timeout"] = value;
        builder.Services.AddNexusHttpClient("Issuer", TimeSpan.FromSeconds(10));
        using var host = builder.Build();
        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync());
        Assert.Equal("Issuer", error.OptionsName);
    }
}
