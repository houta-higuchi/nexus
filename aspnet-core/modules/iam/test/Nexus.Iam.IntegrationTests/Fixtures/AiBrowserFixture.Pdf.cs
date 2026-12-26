using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal sealed partial class AiBrowserFixture
{
    private Dictionary<string, string>? pdf;
    private object? assistantSettings;
    private string ReaderRoot { get { return Path.Combine(root, "fast-api", "page-reader"); } }

    public Task StartMilestoneAsync()
    {
        historySearch = true;
        derivation = true;
        download = true;
        return StartPdfAsync();
    }

    public async Task StartPdfAsync()
    {
        var start = new ProcessStartInfo(Path.Combine(ReaderRoot, ".venv", "bin", "python"), "-I sample.py bundle")
        {
            WorkingDirectory = ReaderRoot, RedirectStandardOutput = true, UseShellExecute = false
        };
        using var process = Process.Start(start)!;
        var data = await process.StandardOutput.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(30));
        await process.WaitForExitAsync();
        Assert.Equal(0, process.ExitCode);
        pdf = JsonSerializer.Deserialize<Dictionary<string, string>>(data)!;
        preview = true;
        await StartWaitAsync();
    }

    public async Task RestartAssistantAsync()
    {
        Assert.True(waiting);
        node!.Kill();
        await node.WaitForExitAsync();
        node.Dispose();
        Assert.Equal(service, await StartServiceAsync(assistantSettings!));
    }
}
