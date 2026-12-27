using System.Diagnostics;
using System.Xml.Linq;
using Xunit;

namespace Nexus.File.IntegrationTests.Fixtures;

// 仅在 run-s3.sh 创建的回环桶构造中断样本。独立列举前后状态，不经被测的清理逻辑。
internal static class CleanupBucket
{
    public static async Task<string> SeedOrphanAsync()
    {
        // 第一页按字典序排在目标之前，均为非 File 键，不应列入孤立对象报告。
        await RequestAsync("PUT", "blobs/00/sample-[0001-0500]");
        var orphan = "blobs/ff/ff/ffff" + Guid.NewGuid().ToString("N")[4..];
        await RequestAsync("PUT", orphan);
        return orphan;
    }

    public static async Task SeedAsync(Guid id)
    {
        var prefix = $"parts/{id:N}/";
        await RequestAsync("PUT", prefix + "[0001-0501]");
        await RequestAsync("POST", prefix + "[0001-0501]?uploads");
        await CheckAsync(prefix, true, 501);
        await CheckAsync(prefix, false, 501);
    }

    public static Task<string> ReadAsync(string key) => RequestAsync("GET", key);

    public static async Task CheckAsync(string prefix, bool uploads, int count)
    {
        var query = uploads ? "?uploads&prefix=" : "?list-type=2&prefix=";
        var root = XElement.Parse(await RequestAsync("GET", query + Uri.EscapeDataString(prefix)));
        var ns = root.Name.Namespace;
        Assert.Equal(uploads ? "ListMultipartUploadsResult" : "ListBucketResult", root.Name.LocalName);
        Assert.Equal("false", root.Element(ns + "IsTruncated")?.Value);
        var entries = root.Elements(ns + (uploads ? "Upload" : "Contents"));
        Assert.Equal(count, entries.Count());
    }

    private static async Task<string> RequestAsync(string method, string path)
    {
        var endpoint = new Uri(Environment.GetEnvironmentVariable("S3_URL")!);
        var bucket = Environment.GetEnvironmentVariable("S3_BUCKET")!;
        var access = Environment.GetEnvironmentVariable("AWS_ACCESS_KEY_ID")!;
        var secret = Environment.GetEnvironmentVariable("AWS_SECRET_ACCESS_KEY")!;
        Assert.True(TransferStorage.UsesS3 && endpoint.IsLoopback && endpoint.Scheme == "http");
        Assert.Matches("^[a-z0-9-]+$", bucket);
        Assert.True(access.All(char.IsAsciiHexDigit) && secret.All(char.IsAsciiHexDigit));
        var host = TransferStorage.UsesVirtualHost;
        var url = host ? $"http://{bucket}.localhost:{endpoint.Port}/" : $"http://127.0.0.1:{endpoint.Port}/{bucket}/";
        var start = new ProcessStartInfo("curl")
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true
        };
        start.Environment.Clear();
        foreach (var arg in new[] { "-q", "--silent", "--fail", "--fail-early", "--max-time", "30", "--noproxy", "*",
                     "--aws-sigv4", host ? "aws:amz:ap-shanghai:s3" : "aws:amz:us-east-1:s3",
                     "--config", "-", "--request", method, url + path })
            start.ArgumentList.Add(arg);
        if (method == "PUT")
        {
            start.ArgumentList.Add("--data");
            start.ArgumentList.Add("sample");
        }
        using var process = Process.Start(start)!;
        await process.StandardInput.WriteLineAsync($"user = \"{access}:{secret}\"");
        process.StandardInput.Close();
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.Equal(0, process.ExitCode);
        return output;
    }
}
