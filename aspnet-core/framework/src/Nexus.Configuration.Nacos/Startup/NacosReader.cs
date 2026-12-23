using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;

namespace Nexus.Configuration.Nacos.Startup;

internal static class NacosReader
{
    internal static async Task<Dictionary<string, string?>> LoadAsync(IConfiguration settings,
        CancellationToken cancellationToken)
    {
        string Required(string key)
        {
            var value = settings[key];
            if (string.IsNullOrWhiteSpace(value))
                throw new InvalidOperationException($"Nacos bootstrap failed (missing {key}).");
            return value;
        }

        if (!Uri.TryCreate(Required("ServerUrl").TrimEnd('/') + "/", UriKind.Absolute, out var server) ||
            server.UserInfo != "" || server.Query != "" || server.Fragment != "" ||
            !server.AbsolutePath.EndsWith("/nacos/", StringComparison.Ordinal) ||
            !(server.Scheme == Uri.UriSchemeHttps || server.Scheme == Uri.UriSchemeHttp && server.IsLoopback))
            throw new InvalidOperationException("Nacos bootstrap failed (invalid ServerUrl).");
        if (!int.TryParse(settings["TimeoutSeconds"] ?? "10", out var seconds) ||
            seconds <= 0 || seconds * 1000L >= uint.MaxValue)
            throw new InvalidOperationException("Nacos bootstrap failed (invalid TimeoutSeconds).");

        var path = QueryHelpers.AddQueryString("v3/client/cs/config", new Dictionary<string, string?>
        {
            ["namespaceId"] = Required("NamespaceId"),
            ["groupName"] = Required("Group"),
            ["dataId"] = Required("DataId")
        });
        using var credentials = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["username"] = Required("Username"),
            ["password"] = Required("Password")
        });
        using var client = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = server.Scheme == Uri.UriSchemeHttps
        })
        {
            BaseAddress = server,
            Timeout = Timeout.InfiniteTimeSpan
        };

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(seconds));
        var ct = deadline.Token;
        var stage = "login";
        try
        {
            using var login = await client.PostAsync("v3/auth/user/login", credentials, ct);
            login.EnsureSuccessStatusCode();
            var identity = await login.Content.ReadFromJsonAsync<JsonElement>(ct);
            var token = identity.GetProperty("accessToken").GetString();
            if (string.IsNullOrWhiteSpace(token)) throw new JsonException();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            stage = "read";
            var response = await client.GetFromJsonAsync<JsonElement>(path, ct);
            var content = ReadContent(response);
            stage = "document";
            var values = NacosDocument.Parse(content);
            ct.ThrowIfCancellationRequested();
            return values;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException($"Nacos {stage} canceled.", cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException($"Nacos {stage} timed out.");
        }
        catch (HttpRequestException exception)
        {
            var reason = exception.StatusCode is { } status ? $"HTTP {(int)status}" : "connection failed";
            throw new InvalidOperationException($"Nacos {stage} failed ({reason}).");
        }
        catch (InvalidDataException)
        {
            throw new InvalidOperationException($"Nacos {stage} failed (service error).");
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or
            KeyNotFoundException or FormatException or ArgumentException or IOException)
        {
            // 不附加原始异常，HTTP 和 JSON 诊断可能携带请求地址、令牌或文档内容。
            throw new InvalidOperationException($"Nacos {stage} failed (invalid content).");
        }
    }

    private static string ReadContent(JsonElement response)
    {
        if (response.GetProperty("code").GetInt32() != 0) throw new InvalidDataException();
        var data = response.GetProperty("data");
        if (data.GetProperty("resultCode").GetInt32() != 200 || data.GetProperty("errorCode").GetInt32() != 0 ||
            data.TryGetProperty("success", out var success) && !success.GetBoolean())
            throw new InvalidDataException();
        return data.GetProperty("content").GetString() ?? "";
    }
}
