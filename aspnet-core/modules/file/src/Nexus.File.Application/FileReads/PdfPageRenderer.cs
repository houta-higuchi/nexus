using Nexus.File.Errors;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Configuration;
using Nexus.File.VersionGrants;
using Volo.Abp.DependencyInjection;

namespace Nexus.File.FileReads;

public sealed class PdfPageRenderer : ITransientDependency
{
    private readonly IConfiguration settings;

    public PdfPageRenderer(IConfiguration settings)
    {
        this.settings = settings;
    }

    public async Task<byte[]> RenderAsync(Stream source, int page, CancellationToken ct)
    {
        var root = settings["File:Preview:PageReader"];
        if (string.IsNullOrEmpty(root) || !Path.IsPathFullyQualified(root)) throw new VersionGrantFailure(VersionGrantErrorCodes.Unavailable);
        var script = Path.Combine(root, "reader.py");
        var python = Path.Combine(root, ".venv", "bin", "python");
        if (!System.IO.File.Exists(script) || !System.IO.File.Exists(python)) throw new VersionGrantFailure(VersionGrantErrorCodes.Unavailable);
        var start = new ProcessStartInfo(python)
        {
            ArgumentList = { "-I", script, "pdf-page", page.ToString(CultureInfo.InvariantCulture) },
            RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false
        };
        start.Environment.Clear();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        var token = timeout.Token;
        using var process = new Process { StartInfo = start };
        try
        {
            if (!process.Start()) throw new VersionGrantFailure(VersionGrantErrorCodes.Unavailable);
            try
            {
                await source.CopyToAsync(process.StandardInput.BaseStream, token);
                process.StandardInput.Close();
                using var output = new MemoryStream();
                var buffer = new byte[65536];
                while (await process.StandardOutput.BaseStream.ReadAsync(buffer, token) is var n && n > 0)
                {
                    if (output.Length + n > 8 * 1024 * 1024) throw new VersionGrantFailure(VersionGrantErrorCodes.Unavailable);
                    output.Write(buffer, 0, n);
                }
                await process.WaitForExitAsync(token);
                if (process.ExitCode != 0 || !output.GetBuffer().AsSpan(0, (int)output.Length)
                    .StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) throw new VersionGrantFailure(VersionGrantErrorCodes.Unavailable);
                return output.ToArray();
            }
            finally
            {
                if (!process.HasExited) process.Kill();
            }
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or
            InvalidOperationException or OperationCanceledException)
        {
            throw new VersionGrantFailure(VersionGrantErrorCodes.Unavailable);
        }
    }
}
