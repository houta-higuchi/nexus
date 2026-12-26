using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nexus.HttpClients.Authorization;

public static class MachineAuthorization
{
    private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    // Only for registered operations without resource plans. Deployment supplies the target and catalog revision.
    public static Task<int> AuthorizeAsync(HttpClient authority, string credential, string proof,
        string application, string api, string operation, string revision, CancellationToken ct) =>
        DecideAsync(authority, credential, proof, application, api, operation, revision, "machine", ct);

    // The target supplies its trusted device directory. Never take the device's factory from the request.
    public static async Task<int> AuthorizeReportAsync(HttpClient authority, string credential, string proof,
        string application, string api, string operation, string revision, Guid organization, string sourceDevice,
        Func<string, CancellationToken, Task<Guid?>> resolveDeviceFactory, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(proof)) return 401;
        if (organization == Guid.Empty || sourceDevice is not { Length: > 0 and <= 100 } ||
            sourceDevice.Trim() != sourceDevice || sourceDevice.Any(char.IsControl) ||
            await resolveDeviceFactory(sourceDevice, ct) != organization) return 403;
        return await DecideAsync(authority, credential, proof, application, api, operation, revision, "machine", ct,
            organization, sourceDevice);
    }

    public static Task<int> AuthorizeUserAsync(HttpClient authority, string credential, string proof,
        string application, string api, string operation, string revision, CancellationToken ct) =>
        DecideAsync(authority, credential, proof, application, api, operation, revision, "user", ct);

    private static async Task<int> DecideAsync(HttpClient authority, string credential, string proof,
        string application, string api, string operation, string revision, string mode, CancellationToken ct,
        Guid? organization = null, string? sourceDevice = null)
    {
        if (string.IsNullOrWhiteSpace(proof)) return 401;
        if (authority.BaseAddress is not { Scheme: "https", UserInfo: "" } || credential.Length < 32) return 503;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/authorization/v1/decisions");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
            request.Headers.Add("X-Nexus-Subject-Proof", proof);
            request.Content = JsonContent.Create(new
            {
                schemaVersion = "1.0", application, api, operation, revision,
                stage = "service", mode, capabilities = Array.Empty<string>(), organization, sourceDevice
            }, options: JsonOptions);
            using var response = await authority.SendAsync(request, ct);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            if ((int)response.StatusCode != 200)
                return ((int)response.StatusCode, body.GetProperty("code").GetString()) switch
                {
                    (401, "Subject") => 401,
                    (403, "Subject" or "Operation") => 403,
                    _ => 503
                };
            return body.GetProperty("schemaVersion").GetString() == "1.0" &&
                body.GetProperty("stage").GetString() == "service" &&
                body.GetProperty("api").GetString() == api && body.GetProperty("operation").GetString() == operation &&
                body.GetProperty("revision").GetString() == revision &&
                !string.IsNullOrWhiteSpace(body.GetProperty("decisionId").GetString()) &&
                !string.IsNullOrWhiteSpace(body.GetProperty("snapshot").GetString()) &&
                (organization == null || body.GetProperty("organization").GetGuid() == organization &&
                    body.GetProperty("sourceDevice").GetString() == sourceDevice) &&
                !body.TryGetProperty("previews", out _) && body.GetProperty("plans").GetArrayLength() == 0 ? 200 : 503;
        }
        catch (Exception error) when (error is HttpRequestException or InvalidOperationException or KeyNotFoundException
            or JsonException or FormatException || error is OperationCanceledException && !ct.IsCancellationRequested)
        {
            return 503;
        }
    }
}
