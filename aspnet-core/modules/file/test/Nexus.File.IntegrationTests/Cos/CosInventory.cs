using System.Diagnostics;
using System.Xml.Linq;

namespace Nexus.File.IntegrationTests.Cos;

// 只供 T07 的独立存储观察端。空桶是前提，清理仍必须逐键匹配本轮请求。
internal sealed class CosInventory
{
    private readonly CosTarget _target;
    private readonly string _credentials;

    public CosInventory(CosTarget target, string access, string secret)
    {
        _target = target;
        if (new[] { access, secret }.Any(value => value.Length is < 1 or > 512 ||
            value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('+' or '/' or '=' or '-' or '_'))))
            throw new InvalidOperationException();
        _credentials = access + ":" + secret;
    }

    private async Task<string> RequestAsync(string path, bool delete = false)
    {
        var start = new ProcessStartInfo("curl")
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.Environment.Clear();
        foreach (var arg in new[] { "-q", "--silent", "--fail", "--max-time", "30", "--noproxy", "*",
                     "--aws-sigv4", "aws:amz:ap-shanghai:s3", "--config", "-", "--request",
                     delete ? "DELETE" : "GET", "--write-out", "\n%{http_code} %{remote_ip}" })
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        await process.StandardInput.WriteLineAsync($"user = \"{_credentials}\"");
        await process.StandardInput.WriteLineAsync($"url = \"https://{_target.Host}/{path}\"");
        process.StandardInput.Close();
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        var split = output.LastIndexOf('\n');
        var status = output[(split + 1)..].Split(' ');
        if (process.ExitCode != 0 || status[0] != (delete ? "204" : "200") ||
            !_target.Approved(System.Net.IPAddress.Parse(status[1])))
            throw new InvalidOperationException();
        return output[..split];
    }

    private async Task<XElement[]> ListAsync(bool uploads)
    {
        var root = XElement.Parse(await RequestAsync(uploads ? "?uploads=" : ""));
        if (root.Name.LocalName != (uploads ? "ListMultipartUploadsResult" : "ListBucketResult") ||
            root.Element(root.Name.Namespace + "IsTruncated")?.Value != "false" ||
            root.Element(root.Name.Namespace + (uploads ? "Bucket" : "Name"))?.Value != _target.Bucket)
            throw new InvalidOperationException();
        return root.Elements(root.Name.Namespace + (uploads ? "Upload" : "Contents")).ToArray();
    }

    public async Task CheckAsync(int minimumStandardObjects = 0)
    {
        if ((await ListAsync(true)).Length != 0) throw new InvalidOperationException();
        var entries = await ListAsync(false);
        if (minimumStandardObjects == 0 ? entries.Length != 0 :
            entries.Count(entry => Key(entry).StartsWith("blobs/", StringComparison.Ordinal)) < minimumStandardObjects ||
            entries.Any(entry => entry.Element(entry.Name.Namespace + "StorageClass")?.Value != "STANDARD"))
            throw new InvalidOperationException();
    }

    public async Task CheckCancelledAsync(Guid upload, bool cleaned)
    {
        var prefix = $"parts/{upload:N}/";
        if ((await ListAsync(true)).Length != 0 ||
            (await ListAsync(false)).Any(entry => Key(entry).StartsWith(prefix, StringComparison.Ordinal)) == cleaned)
            throw new InvalidOperationException();
    }

    public async Task<int> CheckPagesAsync(CosNetwork network)
    {
        // 与同一时刻的完整清单比对，不为制造翻页向桶中批量灌入对象。
        var expected = (await ListAsync(false)).Select(Key).ToHashSet(StringComparer.Ordinal);
        if (expected.Count <= 2 || !expected.All(network.Observed)) throw new InvalidOperationException();
        var pages = 0;
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        var query = "?list-type=2&max-keys=2";
        var next = query;
        while (true)
        {
            var page = XElement.Parse(await RequestAsync(next));
            var ns = page.Name.Namespace;
            var items = page.Elements(ns + "Contents").ToArray();
            if (page.Name.LocalName != "ListBucketResult" || page.Element(ns + "Name")?.Value != _target.Bucket ||
                items.Length is < 1 or > 2 || items.Any(entry => !expected.Remove(Key(entry))))
                throw new InvalidOperationException();
            pages++;
            var truncated = page.Element(ns + "IsTruncated")?.Value;
            if (truncated == "false" && expected.Count == 0) return pages;
            var token = page.Element(ns + "NextContinuationToken")?.Value;
            if (truncated != "true" || string.IsNullOrEmpty(token) || !tokens.Add(token))
                throw new InvalidOperationException();
            next = "?continuation-token=" + Uri.EscapeDataString(token) + "&list-type=2&max-keys=2";
        }
    }

    private static string Key(XElement item) => item.Element(item.Name.Namespace + "Key")!.Value;

    public async Task CleanAsync(CosNetwork network)
    {
        foreach (var uploads in new[] { true, false })
        {
            foreach (var item in await ListAsync(uploads))
            {
                var key = Key(item);
                if (!network.Observed(key)) continue;
                var suffix = uploads ? "?uploadId=" + Uri.EscapeDataString(
                    item.Element(item.Name.Namespace + "UploadId")!.Value) : "";
                await RequestAsync(key + suffix, true);
            }
        }
        await CheckAsync();
    }
}
