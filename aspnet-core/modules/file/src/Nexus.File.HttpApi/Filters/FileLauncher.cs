using Nexus.File.Errors;
using System.Net.Http.Headers;
using System.Text.Json;
using Nexus.File.VersionGrants;
using Volo.Abp.Authorization;

namespace Nexus.File.HttpApi;

internal sealed class FileLauncher : IFileLauncher
{
    private readonly IHttpContextAccessor accessor;
    private readonly IHttpClientFactory clients;
    private readonly IConfiguration settings;

    public FileLauncher(IHttpContextAccessor accessor, IHttpClientFactory clients, IConfiguration settings)
    {
        this.accessor = accessor;
        this.clients = clients;
        this.settings = settings;
    }

    private string Required(string name) =>
        settings["File:Authorization:Launch:" + name] is { Length: > 0 } value ? value : throw new VersionGrantFailure(VersionGrantErrorCodes.Unavailable);

    private static Uri Endpoint(string? address, string path) =>
        Uri.TryCreate(address, UriKind.Absolute, out var root) && root.Scheme == "https" && root.AbsolutePath == "/" &&
        root.UserInfo + root.Query + root.Fragment == "" ? new Uri(root, path) : throw new VersionGrantFailure(VersionGrantErrorCodes.Unavailable);

    public async Task<LaunchReceiptDto> IssueAsync(FileSelectionInput input, CancellationToken ct)
    {
        var http = accessor.HttpContext ?? throw new AbpAuthorizationException();
        if (!http.Items.Remove(typeof(IFileLauncher), out var authorized) || !ReferenceEquals(input, authorized) ||
            !AuthenticationHeaderValue.TryParse(http.Request.Headers.Authorization, out var user))
            throw new AbpAuthorizationException();
        try
        {
            var strict = new JsonSerializerOptions { AllowDuplicateProperties = false };
            using var client = clients.CreateClient("FileLauncher");
            using var parameters = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials", ["target_application"] = "Assistant",
                ["client_id"] = Required("ClientId"), ["client_secret"] = Required("Secret")
            });
            using var token = await client.PostAsync(Endpoint(settings["Issuer"], "/connect/token"), parameters, ct);
            var machine = await token.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(strict, ct);
            var access = machine.GetProperty("access_token").GetString();
            if (access == user.Parameter || string.IsNullOrWhiteSpace(access) ||
                !string.Equals(machine.GetProperty("token_type").GetString(), "Bearer", StringComparison.OrdinalIgnoreCase))
                throw new VersionGrantFailure(VersionGrantErrorCodes.Unavailable);
            var launch = new { input.RequestId, assistantId = Required("AssistantId"), items = input.Versions().Select(x => new { x.FileId, x.VersionId }).ToArray() };
            var callId = Guid.NewGuid();
            const string origin = "File.Qa.Launch";
            const string destination = "FileQa.Issue";
            using var request = new HttpRequestMessage(HttpMethod.Post, "/authorization/v1/file-qa-delegations");
            request.Headers.Authorization = new("Bearer", Required("Issue"));
            request.Headers.Add("X-Nexus-Subject-Proof", access);
            request.Headers.Add("X-Nexus-Upstream-Proof", user.Parameter);
            request.Content = JsonContent.Create(new
            {
                schemaVersion = "1.0", mode = "delegated",
                source = new { application = "File", api = origin, operation = origin, revision = settings["File:Authorization:Revision"] },
                target = new { application = "Assistant", api = destination, operation = destination, revision = Required("Revision") },
                call = new { callId, purpose = "launch", launch }
            });
            using var iam = clients.CreateClient("FileAuthorization");
            using var result = await iam.SendAsync(request, ct);
            if ((int)result.StatusCode == 403) throw new VersionGrantFailure(VersionGrantErrorCodes.Denied);
            var receipt = await result.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(strict, ct);
            var proof = result.Headers.GetValues("X-Nexus-Delegation-Proof").Single();
            if (receipt.EnumerateObject().Count() != 3 || receipt.GetProperty("callId").GetGuid() != callId ||
                receipt.GetProperty("chainId").GetString() is not { Length: > 0 } ||
                receipt.GetProperty("expiresAt").GetDateTimeOffset() <= DateTimeOffset.UtcNow ||
                string.IsNullOrWhiteSpace(proof) || proof == user.Parameter || proof == access) throw new VersionGrantFailure(VersionGrantErrorCodes.Unavailable);
            using var issue = new HttpRequestMessage(HttpMethod.Post, Endpoint(Required("Api"), "/internal/ai/file-launches"));
            issue.Headers.Authorization = new("Bearer", access);
            issue.Headers.Add("X-Nexus-Upstream-Proof", proof);
            issue.Headers.Add("X-Nexus-Call-Id", callId.ToString());
            issue.Content = JsonContent.Create(launch);
            using var response = await client.SendAsync(issue, ct);
            if ((int)response.StatusCode is 403 or 409) throw new VersionGrantFailure((int)response.StatusCode == 403
                ? VersionGrantErrorCodes.Denied : VersionGrantErrorCodes.Launch);
            var body = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(strict, ct);
            if (body.EnumerateObject().Count() != 2 || body.GetProperty("launchId").GetGuid() == Guid.Empty)
                throw new VersionGrantFailure(VersionGrantErrorCodes.Unavailable);
            return new LaunchReceiptDto
            {
                LaunchId = body.GetProperty("launchId").GetGuid(), ExpiresAt = body.GetProperty("expiresAt").GetDateTimeOffset()
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or
            FormatException or InvalidOperationException or KeyNotFoundException or ArgumentException)
        {
            throw new VersionGrantFailure(VersionGrantErrorCodes.Unavailable);
        }
    }
}
