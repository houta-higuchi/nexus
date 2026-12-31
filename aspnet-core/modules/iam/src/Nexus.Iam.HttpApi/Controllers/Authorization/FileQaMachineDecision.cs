using System.Data;
using System.Data.Common;
using System.Text.Json;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Volo.Abp;
using Volo.Abp.Tracing;
using Volo.Abp.Uow;

namespace Nexus.Iam.HttpApi.Authorization;

internal sealed class FileQaMachineDecision
{
    private readonly IConfiguration settings;
    private readonly IHttpClientFactory clients;
    private readonly ISourceMachinePolicy sources;
    private readonly IFileVersionPolicy policy;
    private readonly IFileQaDelegationPolicy tasks;
    private readonly IUnitOfWorkManager units;
    private readonly ICorrelationIdProvider correlations;

    public FileQaMachineDecision(IConfiguration settings, IHttpClientFactory clients, IFileVersionPolicy policy,
        IUnitOfWorkManager units, ICorrelationIdProvider correlations, IFileQaDelegationPolicy tasks, ISourceMachinePolicy sources)
    {
        this.tasks = tasks;
        this.settings = settings;
        this.clients = clients;
        this.policy = policy;
        this.sources = sources;
        this.units = units;
        this.correlations = correlations;
    }

    // Gateway requests have already passed the generic decision envelope checks.
    // Service requests have passed the File QA envelope checks.
    public async Task<IResult> DecideAsync(HttpContext http, IConfigurationSection executor, JsonElement body)
    {
        IResult Error(int status, string code) => Results.Json(new
        {
            code, correlationId = correlations.Get() ?? http.TraceIdentifier
        }, statusCode: status);

        var gateway = executor["Stage"] == "gateway";
        var entry = gateway ? body : body.GetProperty("entry");
        var api = entry.GetProperty("api").GetString()!;
        var revision = entry.GetProperty("revision").GetString()!;
        var clientId = executor["ClientId"];
        var scope = !gateway && api is "FileRead.Revision" or "FileRead.Members";
        var retirement = !gateway && api == "FileRead.Retirement";
        var attachment = !gateway && api == "Attachment.VerifyTask";
        var verify = attachment || !gateway && api == "FileQa.VerifyTask";
        var application = verify ? "Assistant" : "File";
        if ((verify || retirement) && (!http.Request.IsHttps || http.Request.Headers.ContainsKey("Cookie"))) return Error(401, "Subject");
        if (body.GetProperty("mode").GetString() != "machine" || body.EnumerateObject().Count() != (gateway ? 8 : 5) ||
            entry.GetProperty("operation").GetString() != api || !verify && !scope && !retirement && api is not ("FileRead.IndexMetadata" or "FileRead.IndexContent") ||
            retirement && executor.GetSection("Operations").GetChildren().Count() != 1 ||
            executor["Application"] != application || string.IsNullOrWhiteSpace(clientId) ||
            executor["TaskApi"] != null || executor["Delegation"] != null || executor["ReadApi"] != null ||
            executor["UserHttp"] != null || executor["VersionGrants"] != null ||
            executor[attachment ? "AttachmentProfile" : "FileQaProfile"] != (gateway ? null : "machine") ||
            attachment && executor.GetSection("Operations").GetChildren().Count() != 1 ||
            !gateway && !executor.GetSection("Operations").GetChildren().Any(s => s.Value == api) ||
            http.Request.Headers.Keys.Any(key => key.StartsWith("X-Nexus-", StringComparison.OrdinalIgnoreCase) &&
                !key.Equals("X-Nexus-Subject-Proof", StringComparison.OrdinalIgnoreCase)))
            return Error(403, "Operation");
        var proof = http.Request.Headers["X-Nexus-Subject-Proof"];
        if (proof.Count != 1 || string.IsNullOrWhiteSpace(proof[0])) return Error(401, "Subject");
        var ct = http.RequestAborted;
        try
        {
            var binding = retirement ? settings.GetSection("Authorization:FileQa:Retirement") :
                attachment ? settings.GetSection("Authorization:Attachment:Verification") :
                verify ? settings.GetSection("Authorization:FileQa:Verification") : settings.GetSection("Authorization:MachineExecutors").GetChildren()
                .SingleOrDefault(s => s["Application"] == "File" && s["Stage"] == "service" &&
                    s["VersionGrants"] == "machine" && s["Sha256"] is { Length: 64 });
            if (binding?["ClientId"] != clientId || !Uri.TryCreate(settings["Issuer"], UriKind.Absolute, out var issuer) ||
                issuer.Scheme != "https" || issuer.UserInfo.Length > 0) return Error(503, "Unavailable");
            using var client = clients.CreateClient("Issuer");
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(issuer, "/auth/session?machine=true&application=" + application));
            request.Headers.Authorization = new("Bearer", proof[0]);
            using var response = await client.SendAsync(request, ct);
            if (response.StatusCode != System.Net.HttpStatusCode.OK)
                return (int)response.StatusCode is 401 or 403 ? Error(401, "Subject") : Error(503, "Unavailable");
            var actor = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            var subjectId = actor.GetProperty("machineId").GetGuid();
            if (subjectId == Guid.Empty || actor.GetProperty("clientId").GetString() != clientId)
                return Error(403, "Operation");
            var decisionId = Guid.NewGuid().ToString("N");
            using var unit = units.Begin(new AbpUnitOfWorkOptions
            {
                IsTransactional = true, IsolationLevel = IsolationLevel.RepeatableRead
            });
            if (verify)
            {
                var check = await tasks.VerifyMachineAsync(subjectId, clientId, entry, decisionId, executor.Key, ct);
                await unit.CompleteAsync(ct);
                if (check is not { } assignment) return Error(403, "Operation");
                return Results.Ok(new
                {
                    schemaVersion = "1.0", stage = "service", mode = "machine", entry, decisionId,
                    snapshot = assignment.Snapshot,
                    subject = new { subjectId, kind = "service", clientId, assignments = assignment.Assignments }
                });
            }
            if (scope || retirement)
            {
                var access = await sources.EvaluateAsync(subjectId, clientId, api, revision, decisionId, executor.Key, ct);
                await unit.CompleteAsync(ct);
                if (access is not { } grant) return Error(403, "Operation");
                if (retirement) return Results.Ok(new
                {
                    schemaVersion = "1.0", stage = "service", mode = "machine", entry, decisionId,
                    snapshot = grant.Snapshot,
                    subject = new { subjectId, kind = "service", clientId, assignments = grant.Assignments }
                });
                return Results.Ok(new
                {
                    schemaVersion = "1.0", stage = "service", mode = "machine", entry, decisionId,
                    snapshot = grant.Snapshot, authorizationVersion = grant.AuthorizationVersion,
                    subject = new { subjectId, kind = "service", clientId, assignments = grant.Assignments }
                });
            }
            var result = await policy.EvaluateAsync(subjectId, api, revision, decisionId, executor.Key, gateway, null, clientId, ct);
            await unit.CompleteAsync(ct);
            if (result is not { } allowed) return Error(403, "Operation");
            if (gateway) return Results.Ok(new
            {
                schemaVersion = "1.0", stage = "gateway", api, operation = api, revision, decisionId,
                snapshot = allowed.Snapshot, plans = Array.Empty<object>()
            });
            return Results.Ok(new
            {
                schemaVersion = "1.0", stage = "service", mode = "machine", entry, decisionId,
                snapshot = allowed.Snapshot,
                subject = new { subjectId, kind = "service", clientId, assignments = allowed.Assignments }
            });
        }
        catch (BusinessException ex) when (ex.Code == IamErrorCodes.ConcurrencyConflict)
        {
            return attachment ? Error(503, "Unavailable") : Error(409, "Revision");
        }
        catch (Exception ex) when (ex is DbException or HttpRequestException or JsonException or TimeoutException
            or OperationCanceledException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return Error(503, "Unavailable");
        }
    }

    public async Task<IResult> TaskAsync(HttpContext http, IConfigurationSection executor, JsonElement body)
    {
        IResult Error(int status, string code) => Results.Json(new
        {
            code, correlationId = correlations.Get() ?? http.TraceIdentifier
        }, statusCode: status);
        var entry = body.GetProperty("entry");
        var api = entry.GetProperty("operation").GetString()!;
        var application = entry.GetProperty("application").GetString()!;
        var clientId = executor["ClientId"];
        var ct = http.RequestAborted;
        if (body.GetProperty("mode").GetString() != "machine" || body.EnumerateObject().Count() != 6 ||
            !body.GetProperty("taskId").TryGetGuid(out var taskId) || taskId == Guid.Empty ||
            string.IsNullOrWhiteSpace(clientId) ||
            (application, executor["Admission"], api) is not (("File", "FileSource.Dispatch", "FileSource.Send")
                or ("Assistant", "FileQa.Cleanup", "FileQa.Retire")
                or ("Assistant", "Knowledge.Sync", "Knowledge.Consume" or "Knowledge.Reconcile")) ||
            api == "FileQa.Retire" && clientId != settings["Authorization:FileQa:Retirement:ClientId"] ||
            executor.GetSection("Operations").GetChildren().Select(s => s.Value).ToArray() is not [var bound] || bound != api ||
            settings.GetSection("Authorization:MachineExecutors").GetChildren().SingleOrDefault(s =>
                s["Application"] == application && s["Stage"] == "task" && s["TaskApi"] == executor["Admission"] &&
                s["ClientId"] == clientId && s["Source"] == null && s["Worker"] == null)?["Sha256"] is not { Length: 64 } ||
            http.Request.Headers.Keys.Any(key => key.StartsWith("X-Nexus-", StringComparison.OrdinalIgnoreCase) &&
                !key.Equals("X-Nexus-Subject-Proof", StringComparison.OrdinalIgnoreCase))) return Error(403, "Operation");
        if (!Uri.TryCreate(settings["Issuer"], UriKind.Absolute, out var issuer) ||
            issuer.Scheme != "https" || issuer.UserInfo.Length > 0) return Error(503, "Unavailable");
        using var client = clients.CreateClient("Issuer");
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(issuer, "/auth/session?machine=true&application=" + application));
        request.Headers.Authorization = new("Bearer", http.Request.Headers["X-Nexus-Subject-Proof"][0]);
        using var response = await client.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) return (int)response.StatusCode is 401 or 403 ?
            Error(401, "Subject") : Error(503, "Unavailable");
        var actor = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        var subjectId = actor.GetProperty("machineId").GetGuid();
        if (subjectId == Guid.Empty || actor.GetProperty("clientId").GetString() != clientId) return Error(403, "Operation");
        var decisionId = Guid.NewGuid().ToString("N");
        using var unit = units.Begin(new AbpUnitOfWorkOptions
        {
            IsTransactional = true, IsolationLevel = IsolationLevel.RepeatableRead
        });
        var access = await sources.TaskAsync(subjectId, clientId, application, api, entry.GetProperty("revision").GetString()!,
            decisionId, executor.Key, taskId, ct);
        await unit.CompleteAsync(ct);
        if (access is not { } grant) return Error(403, "Operation");
        return Results.Ok(new
        {
            schemaVersion = "1.0", stage = "task", mode = "machine", entry, decisionId, taskId,
            snapshot = grant.Snapshot,
            subject = new { subjectId, kind = "service", clientId, assignments = grant.Assignments }
        });
    }
}
