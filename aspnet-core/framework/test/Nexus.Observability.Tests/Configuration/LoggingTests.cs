using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Nexus.Observability.Extensions;
using Xunit;

namespace Nexus.Observability.Tests.Configuration;

public sealed class LoggingTests
{
    public LoggingTests()
    {
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Host_log_levels_preserve_category_overrides_and_suppress_raw_commands(bool debug)
    {
        var builder = Host.CreateApplicationBuilder();
        if (debug)
        {
            builder.Configuration["Logging:LogLevel:Nexus.Iam"] = "Debug";
            builder.Configuration["Logging:LogLevel:Microsoft"] = "Information";
            builder.Configuration["Logging:LogLevel:Volo.Abp"] = "Error";
        }
        builder.Services.AddNexusObservability(builder.Configuration);
        using var host = builder.Build();
        var factory = host.Services.GetRequiredService<ILoggerFactory>();
        foreach (var category in new[] { "Nexus.Iam.Users", "Nexus.BackgroundWorkers.Scheduling.PeriodicWorker",
            "Nexus.AspNetCore.Middleware.RequestContextMiddleware" })
        {
            var logger = factory.CreateLogger(category);
            Assert.True(logger.IsEnabled(LogLevel.Information));
            Assert.Equal(debug && category == "Nexus.Iam.Users", logger.IsEnabled(LogLevel.Debug));
        }
        var framework = factory.CreateLogger("Microsoft.Extensions.Hosting");
        Assert.Equal(debug, framework.IsEnabled(LogLevel.Information));
        Assert.True(framework.IsEnabled(LogLevel.Warning));
        var abp = factory.CreateLogger("Volo.Abp.Modularity");
        Assert.False(abp.IsEnabled(LogLevel.Information));
        Assert.Equal(!debug, abp.IsEnabled(LogLevel.Warning));
        Assert.True(abp.IsEnabled(LogLevel.Error));
        Assert.False(factory.CreateLogger("Npgsql.Command").IsEnabled(LogLevel.Error));
        Assert.False(factory.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command").IsEnabled(LogLevel.Error));
    }
}
