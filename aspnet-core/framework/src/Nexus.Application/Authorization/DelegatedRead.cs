using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Nexus.Application.Authorization;

/// <summary>One delegated record and one readable field. Other plan shapes are unsupported.</summary>
public sealed class DelegatedRead
{
    private readonly HttpClient authority;
    private readonly string credential;
    private readonly string application;
    private readonly string api;
    private readonly string operation;
    private readonly string revision;
    private readonly string resource;
    private readonly string purpose;
    private readonly string field;

    public DelegatedRead(HttpClient authority, string credential, string application, string api, string operation,
        string revision, string resource, string purpose, string field)
    {
        this.authority = authority;
        this.credential = credential;
        this.application = application;
        this.api = api;
        this.operation = operation;
        this.revision = revision;
        this.resource = resource;
        this.purpose = purpose;
        this.field = field;
    }

    public sealed class Grant
    {
        public readonly Guid Actor;
        public readonly string DecisionId;
        public readonly string Snapshot;
        private readonly bool self;
        private readonly Guid record;

        internal Grant(Guid actor, Guid record, bool self, string decisionId, string snapshot)
        {
            Actor = actor;
            this.record = record;
            this.self = self;
            DecisionId = decisionId;
            Snapshot = snapshot;
        }

        public bool Allows(Guid id, Guid owner) => id == record && (!self || owner == Actor);
    }

    public async Task<string> IssueAsync(Guid record, string userToken, string machineToken, CancellationToken ct)
    {
        var (_, proof) = await DecideAsync(record, userToken, machineToken, true, ct);
        return proof ?? throw Denied(HttpStatusCode.ServiceUnavailable);
    }

    public async Task<Grant> AuthorizeAsync(Guid record, string proof, string machineToken, CancellationToken ct)
    {
        var (grant, _) = await DecideAsync(record, proof, machineToken, false, ct);
        return grant;
    }

    public static JsonElement Plan(string resource, string purpose, string field, Guid record, Guid actor, bool self) =>
        JsonSerializer.SerializeToElement(new
        {
            resource, action = "Read", purpose,
            mandatory = new { type = "comparison", field = "id", @operator = "eq", binding = "record" },
            bindings = new
            {
                record = new { type = "id", values = new[] { record.ToString("D") } },
                actor = new { type = "id", values = new[] { actor.ToString("D") } }
            },
            branches = new[] { new
            {
                id = "read",
                condition = self ? (object)new { type = "comparison", field = "owner", @operator = "eq", binding = "actor" }
                    : new { type = "all" },
                fields = new Dictionary<string, object> { [field] = new { read = "plain", permissions = Array.Empty<string>() } }
            } }
        });

    private async Task<(Grant, string?)> DecideAsync(Guid record, string upstream, string machine, bool issue,
        CancellationToken ct)
    {
        if (record == Guid.Empty || string.IsNullOrWhiteSpace(upstream) || string.IsNullOrWhiteSpace(machine))
            throw Denied(HttpStatusCode.Unauthorized);
        if (authority.BaseAddress is not { Scheme: "https", UserInfo: "" } || credential.Length < 32)
            throw Denied(HttpStatusCode.ServiceUnavailable);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/authorization/v1/decisions");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
        request.Headers.Add("X-Nexus-Subject-Proof", machine);
        request.Headers.Add("X-Nexus-Upstream-Proof", upstream);
        request.Headers.Add("X-Nexus-Record-Id", record.ToString("D"));
        request.Content = JsonContent.Create(new
        {
            schemaVersion = "1.0", application, api, operation, revision, stage = "service", mode = "delegated",
            capabilities = new[] { "comparison" }
        });
        using var response = await authority.SendAsync(request, ct);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.Conflict)
            throw Denied(response.StatusCode);
        if (response.StatusCode != HttpStatusCode.OK) throw Denied(HttpStatusCode.ServiceUnavailable);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        var plan = body.GetProperty("plans").EnumerateArray().Single();
        var actor = plan.GetProperty("bindings").GetProperty("actor").GetProperty("values")[0].GetGuid();
        var decision = body.GetProperty("decisionId").GetString();
        var version = body.GetProperty("snapshot").GetString();
        var self = JsonElement.DeepEquals(plan, Plan(resource, purpose, field, record, actor, true));
        if (body.GetProperty("schemaVersion").GetString() != "1.0" || body.GetProperty("stage").GetString() != "service" ||
            body.GetProperty("api").GetString() != api || body.GetProperty("operation").GetString() != operation ||
            body.GetProperty("revision").GetString() != revision || body.EnumerateObject().Count() != 8 ||
            actor == Guid.Empty || string.IsNullOrWhiteSpace(decision) || string.IsNullOrWhiteSpace(version) ||
            !self && !JsonElement.DeepEquals(plan, Plan(resource, purpose, field, record, actor, false)))
            throw Denied(HttpStatusCode.ServiceUnavailable);
        var proof = response.Headers.TryGetValues("X-Nexus-Delegation-Proof", out var values) ? values.Single() : null;
        if (issue != (proof != null)) throw Denied(HttpStatusCode.Forbidden);
        return (new Grant(actor, record, self, decision, version), proof);
    }

    private static HttpRequestException Denied(HttpStatusCode status) =>
        new HttpRequestException("Delegated read denied.", null, status);
}
