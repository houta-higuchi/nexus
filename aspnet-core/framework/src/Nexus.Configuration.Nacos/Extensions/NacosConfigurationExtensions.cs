using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.CommandLine;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Memory;
using Nexus.Configuration.Nacos.Startup;

namespace Nexus.Configuration.Nacos.Extensions;

public static class NacosConfigurationExtensions
{
    public static async Task AddNacosAsync(this ConfigurationManager configuration,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var settings = configuration.GetSection("Nacos");
        if (!bool.TryParse(settings["Enabled"] ?? "false", out var enabled))
            throw new InvalidOperationException("Nacos bootstrap failed (invalid Enabled).");
        if (!enabled) return;

        var values = await NacosReader.LoadAsync(settings, cancellationToken);
        // ASP.NET Core 在应用文件之前也加载宿主参数，优先以应用级环境变量定位插入点。
        var sources = configuration.Sources;
        var upper = sources.FirstOrDefault(source => source is EnvironmentVariablesConfigurationSource env &&
            string.IsNullOrEmpty(env.Prefix)) ??
            sources.FirstOrDefault(source => source is CommandLineConfigurationSource or ChainedConfigurationSource);
        var index = upper == null ? sources.Count : sources.IndexOf(upper);
        sources.Insert(index, new MemoryConfigurationSource { InitialData = values });
    }
}
