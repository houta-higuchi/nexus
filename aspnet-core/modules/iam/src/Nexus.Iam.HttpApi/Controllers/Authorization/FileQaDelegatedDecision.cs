using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Volo.Abp;
using Volo.Abp.Security.Claims;
using Volo.Abp.Tracing;
using Volo.Abp.Uow;

namespace Nexus.Iam.HttpApi.Authorization;

internal sealed class FileQaDelegatedDecision
{
    private readonly AdminSession session;
    private readonly IConfiguration config;
    private readonly IHttpClientFactory clients;
    private readonly IFileQaDelegationPolicy policy;
    private readonly IDataProtectionProvider keys;
    private readonly IUnitOfWorkManager units;
    private readonly TimeProvider time;
    private readonly IUserTaskPolicy tasks;
    private readonly ICorrelationIdProvider correlations;

    public FileQaDelegatedDecision(AdminSession session, IConfiguration config, IHttpClientFactory clients,
        IFileQaDelegationPolicy policy, IDataProtectionProvider keys, IUnitOfWorkManager units, TimeProvider time, IUserTaskPolicy tasks,
        ICorrelationIdProvider correlations)
    {
        this.session = session;
        this.config = config;
        this.clients = clients;
        this.policy = policy;
        this.keys = keys;
        this.units = units;
        this.time = time;
        this.tasks = tasks;
        this.correlations = correlations;
    }

    private static bool Executor(IConfigurationSection section, string application, string profile, string group) =>
        section["Stage"] == "service" && section["Application"] == application && section[group + "Profile"] == profile &&
        section["Sha256"] is { Length: 64 } hash && hash.All(Uri.IsHexDigit) &&
        section.GetChildren().All(c => c.Key is "Application" or "Stage" or "Sha256" || c.Key == group + "Profile");

    private static bool Single(string? value) =>
        value is { Length: > 0 and <= 16384 } && value.All(c => c is > ' ' and <= '~' and not ',');

    // Only read claims after the issuer has authenticated this exact access token and audience.
    private static JsonElement Claims(string token) =>
        JsonSerializer.Deserialize<JsonElement>(WebEncoders.Base64UrlDecode(token.Split('.')[1]));

    private IResult Error(HttpContext http, int status, string code) =>
        Results.Json(new { code, correlationId = correlations.Get() ?? http.TraceIdentifier }, statusCode: status);

    private static bool ValidLaunch(JsonElement call)
    {
        if (call.EnumerateObject().Count() != 3 || call.GetProperty("purpose").GetString() != "launch" ||
            call.GetProperty("callId").GetGuid() == Guid.Empty) return false;
        var launch = call.GetProperty("launch");
        if (launch.EnumerateObject().Count() != 3 || launch.GetProperty("requestId").GetGuid() == Guid.Empty ||
            launch.GetProperty("assistantId").GetString() is not { Length: > 0 and <= 128 } ||
            launch.GetProperty("items").GetArrayLength() is < 1 or > 10) return false;
        var seen = new HashSet<(Guid, Guid)>();
        foreach (var item in launch.GetProperty("items").EnumerateArray())
        {
            if (item.EnumerateObject().Count() != 2 || !item.GetProperty("fileId").TryGetGuid(out var file) ||
                !item.GetProperty("versionId").TryGetGuid(out var version) || file == Guid.Empty || version == Guid.Empty ||
                !seen.Add((file, version))) return false;
        }
        return true;
    }

    private static bool ValidPreview(JsonElement call, string operation)
    {
        if (call.EnumerateObject().Count() != (operation == "FileRead.Page" ? 5 : 6) || call.GetProperty("purpose").GetString() != "preview" ||
            new[] { "fileId", "versionId", "callId" }.Any(k => !call.GetProperty(k).TryGetGuid(out var id) || id == Guid.Empty))
            return false;
        if (operation == "FileRead.Page") return call.GetProperty("page").GetInt32() is >= 1 and <= 128;
        var first = call.GetProperty("first").GetInt32();
        var last = call.GetProperty("last").GetInt32();
        return first > 0 && last >= first && last - first < 100;
    }

    public Task<IResult> DecideAsync(HttpContext http, IConfigurationSection executor, JsonElement body) =>
        EvaluateAsync(http, executor, false, body);

    public async Task<IResult> EvaluateAsync(HttpContext http, IConfigurationSection? executor, bool issue, JsonElement? input = null, string group = "FileQa")
    {
        var request = http.Request;
        var ct = http.RequestAborted;
        if (!request.IsHttps || executor == null || request.Headers.Authorization.Count != 1) return Error(http, 401, "Caller");
        var scoped = group != "FileQa";
        if (scoped && request.Headers.Keys.Any(h => h.StartsWith("X-Nexus-", StringComparison.OrdinalIgnoreCase) &&
            !h.Equals("X-Nexus-Subject-Proof", StringComparison.OrdinalIgnoreCase) &&
            !h.Equals("X-Nexus-Upstream-Proof", StringComparison.OrdinalIgnoreCase))) return Error(http, 400, "Request");
        if (!request.HasJsonContentType() || request.QueryString.HasValue ||
            request.Headers.ContainsKey("Cookie") || request.Headers.ContainsKey("X-Nexus-Task-Actor") ||
            request.Headers.ContainsKey("X-Nexus-Task-Proof") || request.Headers.ContainsKey("X-Nexus-Task-Id") || request.Headers.ContainsKey("X-Nexus-Delegation-Proof"))
            return Error(http, 400, "Request");
        var subject = request.Headers["X-Nexus-Subject-Proof"].ToString();
        var upstream = request.Headers["X-Nexus-Upstream-Proof"].ToString();
        if (!Single(subject) || !Single(upstream)) return Error(http, 401, "Subject");

        JsonElement body, call, entry;
        string operation;
        string? originApi = null;
        string mode;
        bool task;
        Guid resolved = default;
        try
        {
            body = input ?? await request.ReadFromJsonAsync<JsonElement>(new JsonSerializerOptions { AllowDuplicateProperties = false }, ct);
            call = body.GetProperty("call");
            entry = body.GetProperty(issue ? "target" : "entry");
            mode = body.GetProperty("mode").GetString()!;
            task = mode == "onBehalfTask";
            operation = entry.GetProperty("api").GetString()!;
            var current = operation == "FileRead.Current";
            if (scoped)
            {
                originApi = AssistantScopeCall.Source(group, operation, call, task);
                static bool ValidEntry(JsonElement value) => value.EnumerateObject().Count() == 4 &&
                    value.GetProperty("application").GetString() is { Length: > 0 } &&
                    value.GetProperty("revision").GetString() is { Length: > 0 } &&
                    value.GetProperty("api").GetString() is { Length: > 0 } api && value.GetProperty("operation").GetString() == api;
                if (originApi == null || !ValidEntry(entry) || issue && !ValidEntry(body.GetProperty("source")))
                    return Error(http, 400, "Request");
            }
            if (body.EnumerateObject().Count() != (issue ? 5 : current ? 7 : 6) ||
                current && !issue && (!body.GetProperty("resolvedVersionId").TryGetGuid(out resolved) || resolved == Guid.Empty) ||
                body.GetProperty("schemaVersion").GetString() != "1.0" ||
                !task && mode != "delegated" ||
                !issue && (body.GetProperty("stage").GetString() != "service" ||
                    body.GetProperty("capabilities").GetArrayLength() != 1 ||
                    body.GetProperty("capabilities")[0].GetString() != AssistantScopeCall.Capability(group)) ||
                !scoped &&
                (operation == "FileQa.Issue" ? task || !ValidLaunch(call) :
                operation == "FileRead.Download" ? task || call.EnumerateObject().Count() != 4 ||
                    call.GetProperty("purpose").GetString() != "download" ||
                    new[] { "fileId", "versionId", "callId" }.Any(k => !call.GetProperty(k).TryGetGuid(out var id) || id == Guid.Empty) :
                operation is "FileRead.Lines" or "FileRead.Page" ? task || !ValidPreview(call, operation) :
                current ? task || call.EnumerateObject().Count() != 4 || call.GetProperty("purpose").GetString() != "qa" ||
                    call.GetProperty("requireCurrent").ValueKind != JsonValueKind.True ||
                    new[] { "fileId", "callId" }.Any(k => !call.GetProperty(k).TryGetGuid(out var id) || id == Guid.Empty) :
                operation is not ("FileRead.Check" or "FileRead.Metadata" or "FileRead.Content") ||
                call.EnumerateObject().Count() != (task ? 6 : 5) ||
                task && (!call.GetProperty("taskId").TryGetGuid(out var taskId) || taskId == Guid.Empty) ||
                call.GetProperty("purpose").GetString() != "qa" ||
                call.GetProperty("requireCurrent").ValueKind is not (JsonValueKind.False or JsonValueKind.True) ||
                new[] { "fileId", "versionId", "callId" }.Any(k => !call.GetProperty(k).TryGetGuid(out var id) || id == Guid.Empty)))
                return Error(http, 400, "Request");
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return Error(http, 400, "Request");
        }
        try
        {
            var reverse = operation == "FileQa.Issue";
            var origin = reverse ? "File" : "Assistant";
            var destination = reverse ? "Assistant" : "File";
            var preview = operation is "FileRead.Lines" or "FileRead.Page";
            var download = operation == "FileRead.Download";
            var sourceApi = originApi ?? (reverse ? "File.Qa.Launch" : task ? "FileQa.Run" :
                download ? "FileQa.DelegateDownload" : preview ? "FileQa.DelegatePreview" : "FileQa.DelegateQa");
            var binding = config.GetSection($"Authorization:{group}:Bindings").GetChildren().SingleOrDefault(b =>
                b[issue ? "Source" : "Target"] == executor.Key && b["Mode"] == mode &&
                (scoped ? b.Key == (task ? "worker" : "online") : b["Purpose"] == (reverse ? "launch" : "qa")) &&
                b.GetSection(download ? "DownloadOperations" : preview ? "PreviewOperations" : "Operations").GetChildren().Any(x => x.Value == operation));
            if (binding?["Source"] is not { Length: > 0 } from || binding["Target"] is not { Length: > 0 } to ||
                !Executor(config.GetSection("Authorization:MachineExecutors:" + from), origin, "issue", group) ||
                !Executor(config.GetSection("Authorization:MachineExecutors:" + to), destination, "target", group) ||
                reverse && binding["AssistantId"] != call.GetProperty("launch").GetProperty("assistantId").GetString() ||
                binding["ClientId"] is not { Length: > 0 } clientId ||
                !Guid.TryParseExact(binding["RoleId"], "D", out var role) || role == Guid.Empty ||
                !int.TryParse(binding["LifetimeSeconds"], out var seconds) || seconds is < 1 or > 60 ||
                binding["SourceRevision"] is not { Length: > 0 } sourceRevision ||
                binding["TargetRevision"] is not { Length: > 0 } revision) return Error(http, 403, "Operation");
            var all = config.GetSection($"Authorization:{group}:Bindings").GetChildren();
            if (scoped) all = all.Concat(new[] { "Attachment", "Statistics", "FileQa" }.Where(g => g != group)
                .SelectMany(g => config.GetSection($"Authorization:{g}:Bindings").GetChildren()));
            if (all.Any(x => x.Path != binding.Path && (x["Source"] == from || x["Target"] == to ||
                x["ClientId"] == clientId || Guid.TryParse(x["RoleId"], out var other) && role == other)))
                return Error(http, 403, "Operation");
            var source = JsonSerializer.SerializeToElement(new
            {
                application = origin, api = sourceApi, operation = sourceApi, revision = sourceRevision
            });
            var target = JsonSerializer.SerializeToElement(new { application = destination, api = operation, operation, revision });
            if (scoped && (entry.GetProperty("revision").GetString() != revision ||
                issue && body.GetProperty("source").GetProperty("revision").GetString() != sourceRevision))
                return Error(http, 503, "Unavailable");
            if (!JsonElement.DeepEquals(target, entry) ||
                issue && (!body.TryGetProperty("source", out var supplied) || !JsonElement.DeepEquals(source, supplied)))
                return Error(http, 403, "Operation");
            if (!Uri.TryCreate(config["Issuer"], UriKind.Absolute, out var issuer) || issuer.Scheme != "https" || issuer.UserInfo.Length > 0)
                return Error(http, 503, "Unavailable");
            using var client = clients.CreateClient("Issuer");
            using var check = new HttpRequestMessage(HttpMethod.Get, new Uri(issuer, "/auth/session?machine=true&application=" + destination));
            check.Headers.Authorization = new("Bearer", subject);
            using var verified = await client.SendAsync(check, ct);
            if (!verified.IsSuccessStatusCode)
                return (int)verified.StatusCode is 401 or 403 ? Error(http, 401, "Subject") : Error(http, 503, "Unavailable");
            var caller = await verified.Content.ReadFromJsonAsync<JsonElement>(ct);
            var machine = caller.GetProperty("machineId").GetGuid();
            if (machine == Guid.Empty || caller.GetProperty("clientId").GetString() != clientId) return Error(http, 401, "Subject");
            var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(subject)));
            var submit = binding["Submit"];
            var worker = binding["Worker"];
            if (task && (!TaskExecutor(submit, "service", "Worker", worker, group) || !TaskExecutor(worker, "task", "Source", submit, group)))
                return Error(http, 403, "Operation");
            var protector = keys.CreateProtector(task ? $"Nexus.Iam.{group}.Task.v1" : $"Nexus.Iam.{group}.Online.v1", binding.Key, from, to, issuer.AbsoluteUri,
                source.GetRawText(), target.GetRawText(), clientId, machine.ToString("D"), role.ToString("D"), fingerprint);
            var decision = Guid.NewGuid();
            var chain = decision;
            Guid actor, sid;
            string presenter;
            var expiresAt = time.GetUtcNow().AddSeconds(seconds);
            if (task)
                protector = protector.CreateProtector(submit!, worker!);
            if (issue && task)
            {
                var relation = UserTaskDecision.Relation(keys, submit!, worker!, "Assistant",
                    sourceApi, sourceApi, call.GetProperty("taskId").GetGuid());
                if (!Guid.TryParseExact(relation.Unprotect(upstream), "D", out actor) || actor == Guid.Empty)
                    return Error(http, 401, "Subject");
                sid = Guid.Empty;
                presenter = worker!;
                var expiry = DateTimeOffset.FromUnixTimeSeconds(Claims(subject).GetProperty("exp").GetInt64());
                if (expiry < expiresAt) expiresAt = expiry;
            }
            else if (issue)
            {
                var status = await session.AuthenticateAsync(http, "Bearer " + upstream, origin);
                if (status != 200) return Error(http, status, status == 503 ? "Unavailable" : "Subject");
                actor = Guid.Parse(http.User.FindFirst(AbpClaimTypes.UserId)!.Value);
                var claims = Claims(upstream);
                sid = claims.GetProperty("sid").GetGuid();
                presenter = claims.GetProperty("client_id").GetString()!;
                foreach (var payload in new[] { claims, Claims(subject) })
                {
                    var expiry = DateTimeOffset.FromUnixTimeSeconds(payload.GetProperty("exp").GetInt64());
                    if (expiry < expiresAt) expiresAt = expiry;
                }
            }
            else
            {
                var proof = JsonSerializer.Deserialize<JsonElement>(protector.Unprotect(upstream));
                actor = proof.GetProperty("actor").GetGuid();
                sid = proof.GetProperty("sid").GetGuid();
                presenter = proof.GetProperty("presenter").GetString()!;
                chain = proof.GetProperty("chain").GetGuid();
                expiresAt = proof.GetProperty("expiresAt").GetDateTimeOffset();
                var bound = proof.GetProperty("call");
                if (chain == decision || expiresAt <= time.GetUtcNow())
                    return Error(http, 401, "Subject");
                if (!JsonElement.DeepEquals(bound, call))
                {
                    // 有效启动证明绑定的同一次调用，无权更改原选版或其他启动实参。
                    if (reverse && JsonElement.DeepEquals(bound.GetProperty("callId"), call.GetProperty("callId")))
                        return Error(http, 403, "Operation");
                    return Error(http, 401, "Subject");
                }
            }
            if (task && !await VerifyTaskAsync(issuer, actor, clientId, target, call, group, ct))
                return Error(http, 403, "Operation");
            using var unit = units.Begin(new AbpUnitOfWorkOptions { IsTransactional = true, IsolationLevel = IsolationLevel.RepeatableRead });
            var result = await policy.EvaluateAsync(actor, sid, presenter, machine, clientId, role, source, target, call,
                resolved == Guid.Empty ? null : resolved, chain, decision, executor.Key, expiresAt, ct);
            await unit.CompleteAsync(ct);
            if (result is not { } allowed) return Error(http, 403, "Operation");
            if (expiresAt <= time.GetUtcNow()) return Error(http, 401, "Subject");
            var chainId = chain.ToString("N");
            if (issue)
            {
                http.Response.Headers["X-Nexus-Delegation-Proof"] = protector.Protect(
                    JsonSerializer.Serialize(new { actor, sid, presenter, chain, expiresAt, call }));
                return Results.Ok(new { callId = call.GetProperty("callId"), chainId, expiresAt });
            }
            if (operation == "FileRead.Current")
                return Results.Ok(new
                {
                    schemaVersion = "1.0", stage = "service", mode, entry, decisionId = decision.ToString("N"),
                    snapshot = allowed.Snapshot, subject = allowed.Subject, service = allowed.Service, chainId, call,
                    resolvedVersionId = resolved
                });
            return Results.Ok(new
            {
                schemaVersion = "1.0", stage = "service", mode, entry, decisionId = decision.ToString("N"),
                snapshot = allowed.Snapshot, subject = allowed.Subject, service = allowed.Service, chainId, call
            });
        }
        catch (CryptographicException)
        {
            return Error(http, 401, "Subject");
        }
        catch (BusinessException ex) when (ex.Code == IamErrorCodes.ConcurrencyConflict)
        {
            return group == "FileQa" ? Error(http, 409, "Revision") : Error(http, 503, "Unavailable");
        }
        catch (Exception ex) when (ex is DbException or HttpRequestException or JsonException or TimeoutException
            or OperationCanceledException or InvalidOperationException or KeyNotFoundException or FormatException
            or IndexOutOfRangeException or ArgumentException)
        {
            return Error(http, 503, "Unavailable");
        }
    }

    // 本地用途使用任务发起关系，逐次复核准入、本人和所需资料字段。不能转作 File 委派证明。
    public async Task<IResult> TaskDataAsync(HttpContext http, IConfigurationSection executor, JsonElement body, string group = "FileQa")
    {
        var entry = body.GetProperty("entry");
        var api = entry.GetProperty("api").GetString();
        var binding = config.GetSection($"Authorization:{group}:Bindings:worker");
        var source = binding["Submit"];
        var worker = binding["Worker"];
        var admission = group + ".Run";
        if (!http.Request.IsHttps || http.Request.Headers.ContainsKey("Cookie") ||
            http.Request.Headers.Keys.Any(h => h.StartsWith("X-Nexus-", StringComparison.OrdinalIgnoreCase) &&
                !h.Equals("X-Nexus-Subject-Proof", StringComparison.OrdinalIgnoreCase)) ||
            executor["Application"] != "Assistant" || executor["Admission"] != admission ||
            executor["ClientId"] != null || executor["Worker"] != worker || executor["Source"] != null ||
            binding["Mode"] != "onBehalfTask" || group == "FileQa" && binding["Purpose"] != "qa" ||
            binding["SourceRevision"] != entry.GetProperty("revision").GetString() ||
            !TaskExecutor(source, "service", "Worker", worker, group) || !TaskExecutor(worker, "task", "Source", source, group) ||
            (group == "Attachment"
                ? api is not ("Attachment.Parse" or "Attachment.Retrieve" or "Attachment.Rerank" or "Attachment.Model" or "Attachment.Publish" or "Attachment.Meter")
                : api is not ("FileQa.Parse" or "FileQa.Retrieve" or "FileQa.Expand" or "FileQa.Tool" or "FileQa.Rerank" or "FileQa.Model" or "FileQa.Publish")) ||
            !executor.GetSection("Operations").GetChildren().Any(x => x.Value == api) ||
            body.EnumerateObject().Count() != 6 || !body.GetProperty("taskId").TryGetGuid(out var id) || id == Guid.Empty)
            return Error(http, 403, "Operation");
        var ct = http.RequestAborted;
        try
        {
            var relation = UserTaskDecision.Relation(keys, source!, worker!, "Assistant", admission, admission, id);
            if (!Guid.TryParseExact(relation.Unprotect(http.Request.Headers["X-Nexus-Subject-Proof"].ToString()), "D", out var actor)
                || actor == Guid.Empty) return Error(http, 401, "Subject");
            var decisionId = Guid.NewGuid().ToString("N");
            using var unit = units.Begin(new AbpUnitOfWorkOptions { IsTransactional = true, IsolationLevel = IsolationLevel.RepeatableRead });
            var accepted = await tasks.EvaluateAsync(actor, id, source!, worker!, "Assistant", admission, admission,
                "task", entry.GetProperty("revision").GetString()!, decisionId, ct);
            var use = accepted == null ? null : await policy.SiteAsync(actor, entry, decisionId, executor.Key, "task", ct);
            await unit.CompleteAsync(ct);
            if (use is not { } allowed) return Error(http, 403, "Operation");
            return Results.Ok(new
            {
                schemaVersion = "1.0", stage = "task", mode = "onBehalfTask", entry, taskId = id, decisionId,
                snapshot = allowed.Snapshot, subject = new { kind = "user", subjectId = actor, assignments = allowed.Rows }
            });
        }
        catch (CryptographicException)
        {
            return Error(http, 401, "Subject");
        }
        catch (BusinessException ex) when (ex.Code == IamErrorCodes.ConcurrencyConflict)
        {
            return group == "FileQa" ? Error(http, 409, "Revision") : Error(http, 503, "Unavailable");
        }
        catch (Exception ex) when (ex is DbException or TimeoutException or OperationCanceledException or InvalidOperationException)
        {
            return Error(http, 503, "Unavailable");
        }
    }

    private bool TaskExecutor(string? name, string stage, string peer, string? other, string group)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(other) || name == other) return false;
        var executor = config.GetSection("Authorization:MachineExecutors:" + name);
        return executor["Application"] == "Assistant" && executor["Stage"] == stage &&
            executor["TaskApi"] == group + ".Run" && executor[peer] == other &&
            executor["Sha256"] is { Length: 64 } hash && hash.All(Uri.IsHexDigit) &&
            executor.GetChildren().All(x => x.Key is "Application" or "Stage" or "TaskApi" or "Sha256" || x.Key == peer);
    }

    // No database transaction spans the callback. Only the separately authenticated Assistant
    // verification route can confirm the current lease and immutable arguments of this call.
    private async Task<bool> VerifyTaskAsync(Uri issuer, Guid actor, string clientId,
        JsonElement target, JsonElement call, string group, CancellationToken ct)
    {
        var settings = config.GetSection($"Authorization:{group}:Verification");
        if (!Uri.TryCreate(settings["Origin"], UriKind.Absolute, out var origin) ||
            origin.Scheme != "https" || origin.UserInfo.Length != 0 || origin.PathAndQuery != "/" ||
            origin.Fragment.Length != 0 || settings["ClientId"] is not { Length: > 0 } verifier ||
            settings["Secret"] is not { Length: >= 32 } secret || verifier == clientId)
            throw new InvalidOperationException();
        using var auth = clients.CreateClient("Issuer");
        using var credentials = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials", ["target_application"] = "Assistant",
            ["client_id"] = verifier, ["client_secret"] = secret
        });
        using var response = await auth.PostAsync(new Uri(issuer, "/connect/token"), credentials, ct);
        if ((int)response.StatusCode != 200) throw new HttpRequestException();
        var token = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        var bearer = token.GetProperty("access_token").GetString();
        if (!Single(bearer) || !string.Equals(token.GetProperty("token_type").GetString(), "Bearer",
            StringComparison.OrdinalIgnoreCase)) throw new HttpRequestException();
        var id = call.GetProperty("taskId").GetGuid();
        var attachment = group == "Attachment";
        var tasks = attachment ? "private-attachment-tasks" : "file-tasks";
        using var assistant = clients.CreateClient(attachment ? "AttachmentTask" : "AssistantTask");
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(origin, $"/internal/ai/{tasks}/{id:D}/verify"));
        request.Headers.Authorization = new("Bearer", bearer);
        request.Content = JsonContent.Create(new { actorId = actor, clientId, target, call });
        using var check = await assistant.SendAsync(request, ct);
        if ((int)check.StatusCode == 204) return true;
        if ((int)check.StatusCode == 404) return false;
        throw new HttpRequestException();
    }
}
