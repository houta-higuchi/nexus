using System.Diagnostics;
using Xunit;

namespace Nexus.File.IntegrationTests.Cos;

public sealed class CosAcceptanceTests
{
    public CosAcceptanceTests()
    {
    }

    [Theory]
    [InlineData("--cos-acceptance")]
    [InlineData("--cos-cleanup")]
    public async Task Acceptance_without_opt_in_stops_before_preflightAsync(string mode)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.Environment.Clear();
        foreach (var name in new[] { "HOME", "PATH", "DOTNET_ROOT", "SystemRoot" })
            start.Environment[name] = Environment.GetEnvironmentVariable(name);
        start.ArgumentList.Add(typeof(CosAcceptanceTests).Assembly.Location);
        start.ArgumentList.Add(mode);
        using var process = Process.Start(start)!;
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(1, process.ExitCode);
        Assert.Equal("BLOCKED/FAILED", (await process.StandardOutput.ReadToEndAsync()).Trim());
        Assert.Empty(await process.StandardError.ReadToEndAsync());
    }
}
