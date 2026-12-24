using System.Text;
using Microsoft.Extensions.Configuration;
using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Content;

namespace Nexus.File.Files;

public sealed class KkRenderer
{
    public const int MaxBytes = 32 * 1024 * 1024;
    private readonly HttpClient _client;
    private readonly PreviewSources _sources;
    private readonly Uri? _renderer;
    private readonly Uri? _origin;
    private readonly TimeSpan _timeout;

    public KkRenderer(HttpClient client, PreviewSources sources, IConfiguration settings)
    {
        _client = client;
        _timeout = TimeSpan.FromSeconds(int.TryParse(settings["File:Preview:TimeoutSeconds"], out var seconds)
            && seconds is >= 1 and <= 120 ? seconds : 30);
        _sources = sources;
        _renderer = Root(settings["File:Preview:Renderer"]);
        _origin = Root(settings["File:Preview:Origin"]);
    }

    private static Uri? Root(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var root) && root.Scheme is "http" or "https" &&
        root.UserInfo == "" && root.PathAndQuery == "/" && root.Fragment == "" ? root : null;

    public async Task<IRemoteStreamContent> RenderAsync(FileVersion version, long size, CancellationToken ct)
    {
        if (_renderer == null || _origin == null) throw new BusinessException(PreviewErrorCodes.Disabled);
        var ext = version.Extension.ToLowerInvariant();
        var type = ext switch
        {
            ".docx" or ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            _ => throw new BusinessException(PreviewErrorCodes.Unsupported)
        };
        if (size > MaxBytes) throw new BusinessException(PreviewErrorCodes.TooLarge);
        var name = version.Id.ToString("N") + ext;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(_timeout);
        var ticket = _sources.Add(version.FileId, version.Id, name);
        try
        {
            var source = new Uri(_origin, $"internal/file-preview/{name}?ticket={ticket}").AbsoluteUri;
            var encoded = Uri.EscapeDataString(Convert.ToBase64String(Encoding.UTF8.GetBytes(source)));
            var html = await _client.GetStringAsync(new Uri(_renderer, $"onlinePreview?kkagent=true&url={encoded}"), limit.Token);
            // 只接受此版本对应的模板。绝不跟随 HTML 中提供的地址。
            var converted = $"{version.Id:N}docx.pdf";
            var target = new Uri(_renderer, ext == ".docx" ? converted : $"getCorsFile?urlPath={encoded}");
            var expected = ext switch
            {
                ".docx" => $"var url = '{target.AbsoluteUri}'",
                ".pdf" => $"var url = '{source}'",
                _ => $"data-original-url=\"{source}\""
            };
            if (!html.Contains(expected, StringComparison.Ordinal)) throw new BusinessException(PreviewErrorCodes.Failed);
            var data = await _client.GetByteArrayAsync(target, limit.Token);
            if (!Matches(data, type)) throw new BusinessException(PreviewErrorCodes.Failed);
            return new RemoteStreamContent(new MemoryStream(data, writable: false), null, type, data.Length);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new BusinessException(PreviewErrorCodes.Timeout);
        }
        catch (Exception error) when (error is HttpRequestException or IOException)
        {
            throw new BusinessException(PreviewErrorCodes.Failed);
        }
        finally
        {
            _sources.Remove(ticket);
        }
    }

    private static bool Matches(ReadOnlySpan<byte> data, string type) => type switch
    {
        "application/pdf" => data.StartsWith("%PDF-"u8) && data.IndexOf("%%EOF"u8) > 0,
        "image/png" => data.StartsWith((ReadOnlySpan<byte>)[137, 80, 78, 71, 13, 10, 26, 10]),
        "image/jpeg" => data.StartsWith((ReadOnlySpan<byte>)[255, 216, 255]),
        _ => false
    };
}
