using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Nexus.Application.Authorization;

public sealed class TaskAuthorization
{
    private readonly AuthorizationExecution<Snapshot> execution = new AuthorizationExecution<Snapshot>();
    private readonly HttpClient authority;
    private readonly string credential;
    private readonly string application;
    private readonly string api;
    private readonly string operation;
    private readonly string revision;

    public TaskAuthorization(HttpClient authority, string credential, string application, string api, string operation,
        string revision)
    {
        this.authority = authority;
        this.credential = credential;
        this.application = application;
        this.api = api;
        this.operation = operation;
        this.revision = revision;
    }

    public sealed class Snapshot
    {
        public readonly Guid Actor;
        public readonly bool IsSystem;
        public readonly Guid TaskId;
        public readonly string Operation;
        public readonly string DecisionId;
        public readonly string Version;

        internal Snapshot(Guid actor, bool system, Guid taskId, string operation, string decisionId, string version)
        {
            Actor = actor;
            IsSystem = system;
            TaskId = taskId;
            Operation = operation;
            DecisionId = decisionId;
            Version = version;
        }
    }

    public Snapshot? Current { get { return execution.Current; } }

    public async Task<string> SubmitAsync(Guid taskId, string userToken, CancellationToken ct)
    {
        var (_, proof) = await DecideAsync(taskId, "service", "user", userToken, ct);
        return proof ?? throw Unavailable();
    }

    public Task RunUserAsync(Guid taskId, string proof, Func<Task> action, CancellationToken ct) =>
        RunAsync(taskId, "onBehalfTask", proof, action, ct);

    public Task RunSystemAsync(Guid taskId, string machineToken, Func<Task> action, CancellationToken ct) =>
        RunAsync(taskId, "machine", machineToken, action, ct);

    private async Task RunAsync(Guid taskId, string mode, string proof, Func<Task> action, CancellationToken ct)
    {
        var (snapshot, _) = await DecideAsync(taskId, "task", mode, proof, ct);
        ct.ThrowIfCancellationRequested();
        await execution.RunAsync(snapshot, async () =>
        {
            await action();
            return true;
        });
    }

    private async Task<(Snapshot, string?)> DecideAsync(Guid taskId, string stage, string mode, string proof,
        CancellationToken ct)
    {
        if (taskId == Guid.Empty || string.IsNullOrWhiteSpace(proof))
            throw new HttpRequestException("Task identity required.", null, HttpStatusCode.Unauthorized);
        if (authority.BaseAddress is not { Scheme: "https", UserInfo: "" } || credential.Length < 32)
            throw Unavailable();

        using var request = new HttpRequestMessage(HttpMethod.Post, "/authorization/v1/decisions");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
        request.Headers.Add("X-Nexus-Task-Id", taskId.ToString("D"));
        request.Headers.Add("X-Nexus-Subject-Proof", proof);
        request.Content = JsonContent.Create(new
        {
            schemaVersion = "1.0", application, api, operation, revision, stage, mode, capabilities = Array.Empty<string>()
        });
        using var response = await authority.SendAsync(request, ct);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.Conflict)
            throw new HttpRequestException("Task denied.", null, response.StatusCode);
        if (response.StatusCode != HttpStatusCode.OK) throw Unavailable();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        if (body.GetProperty("schemaVersion").GetString() != "1.0" || body.GetProperty("stage").GetString() != stage ||
            body.GetProperty("api").GetString() != api || body.GetProperty("operation").GetString() != operation ||
            body.GetProperty("revision").GetString() != revision || body.GetProperty("plans").GetArrayLength() != 0 ||
            body.EnumerateObject().Count() != 8 ||
            !Guid.TryParseExact(response.Headers.GetValues("X-Nexus-Task-Actor").Single(), "D", out var actor) ||
            actor == Guid.Empty || response.Headers.GetValues("X-Nexus-Task-Id").Single() != taskId.ToString("D"))
            throw Unavailable();
        var decision = body.GetProperty("decisionId").GetString();
        var version = body.GetProperty("snapshot").GetString();
        if (string.IsNullOrWhiteSpace(decision) || string.IsNullOrWhiteSpace(version)) throw Unavailable();
        return (new Snapshot(actor, mode == "machine", taskId, operation, decision, version),
            stage == "service" ? response.Headers.GetValues("X-Nexus-Task-Proof").Single() : null);
    }

    private static HttpRequestException Unavailable() =>
        new HttpRequestException("Task authorization unavailable.", null, HttpStatusCode.ServiceUnavailable);
}
