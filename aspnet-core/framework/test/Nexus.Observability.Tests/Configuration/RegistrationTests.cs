using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexus.Observability.Configuration;
using Nexus.Observability.Extensions;
using Xunit;

namespace Nexus.Observability.Tests.Configuration;

public sealed class RegistrationTests
{
    private const string Prefix = "Nexus:Observability:";

    public RegistrationTests()
    {
    }

    [Theory]
    [InlineData("Enabled", "private")]
    [InlineData("Otlp:Endpoint", "http://private:passwd@example.org")]
    [InlineData("Otlp:Protocol", "private")]
    [InlineData("ServiceName", "private?")]
    [InlineData("Tracing:SamplingRatio", "NaN")]
    [InlineData("Tracing:SamplingRatio", "-0.1")]
    [InlineData("Tracing:SamplingRatio", "1.1")]
    [InlineData("Tracing:ApplicationServices", "private")]
    [InlineData("Logging:MinimumLevel", "99")]
    [InlineData("Metrics:ExportIntervalSeconds", "0")]
    [InlineData("Metrics:ExportIntervalSeconds", "2147483647")]
    public void Invalid_configuration_only_reports_the_key(string key, string value)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration[Prefix + "Enabled"] = "true";
        builder.Configuration[Prefix + "ServiceName"] = "nexus-worker";
        builder.Configuration[Prefix + "Otlp:Endpoint"] = "http://localhost:4317";
        builder.Configuration[Prefix + key] = value;
        var error = Assert.Throws<InvalidOperationException>(() =>
            builder.Services.AddNexusObservability(builder.Configuration));
        Assert.Equal(Prefix + key, error.Message);
        Assert.DoesNotContain("private", error.ToString());
        Assert.Null(error.InnerException);
    }

    [Fact]
    public void Registration_freezes_the_effective_host_configuration_until_restart()
    {
        var configuration = new ConfigurationManager();
        static Dictionary<string, string?> Layer(string value) => new Dictionary<string, string?>
        {
            [Prefix + "Metrics:ExportIntervalSeconds"] = value
        };
        configuration[Prefix + "Enabled"] = "true";
        configuration[Prefix + "ServiceName"] = "nexus-worker";
        configuration[Prefix + "Otlp:Endpoint"] = "http://localhost:4317";

        var defaults = Register();
        Assert.True(defaults.Tracing && defaults.Metrics && defaults.Logging);
        Assert.Equal(1, defaults.SamplingRatio);
        Assert.Equal(LogLevel.Information, defaults.MinimumLevel);
        Assert.Equal(15, defaults.ExportIntervalSeconds);

        configuration.AddInMemoryCollection(Layer("12"));
        Assert.Equal(12, Register().ExportIntervalSeconds);
        // Nacos 插入本地配置之后的启动快照。
        configuration.AddInMemoryCollection(Layer("10"));
        Assert.Equal(10, Register().ExportIntervalSeconds);
        var prefix = Guid.NewGuid().ToString("N");
        var key = prefix + "Nexus__Observability__Metrics__ExportIntervalSeconds";
        Environment.SetEnvironmentVariable(key, "8");
        try
        {
            configuration.AddEnvironmentVariables(prefix);
            Assert.Equal(8, Register().ExportIntervalSeconds);
        }
        finally
        {
            Environment.SetEnvironmentVariable(key, null);
        }
        configuration.AddCommandLine(["--" + Prefix + "Metrics:ExportIntervalSeconds=6"]);
        Assert.Equal(6, Register().ExportIntervalSeconds);
        configuration.AddInMemoryCollection(Layer("4"));
        var snapshot = Register();
        configuration[Prefix + "Metrics:ExportIntervalSeconds"] = "2";
        Assert.Equal(4, snapshot.ExportIntervalSeconds);
        Assert.Equal(2, Register().ExportIntervalSeconds);

        ObservabilityOptions Register()
        {
            using var services = new ServiceCollection().AddNexusObservability(configuration).BuildServiceProvider();
            return services.GetRequiredService<IOptions<ObservabilityOptions>>().Value;
        }
    }
}
