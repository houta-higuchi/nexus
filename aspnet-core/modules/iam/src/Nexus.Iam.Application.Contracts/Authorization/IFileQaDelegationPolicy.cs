using System.Text.Json;

namespace Nexus.Iam.Authorization;

public interface IFileQaDelegationPolicy
{
    Task<(string Snapshot, JsonElement[] Assignments)?> VerifyMachineAsync(Guid machine, string clientId,
        JsonElement entry, string decisionId, string executor, CancellationToken ct);
    Task<(string Snapshot, JsonElement[] Rows)?> SiteAsync(Guid actor, JsonElement entry, string decisionId,
        string executor, string stage, CancellationToken ct);
    Task<bool> IsGrantTargetAsync(JsonElement target, Guid actor, CancellationToken ct);
    Task<(string Snapshot, JsonElement Subject, JsonElement Service)?> EvaluateAsync(Guid actor, Guid session,
        string presenter, Guid machine, string clientId, Guid roleId, JsonElement source, JsonElement target,
        JsonElement call, Guid? resolvedVersionId, Guid chain, Guid decision, string executor, DateTimeOffset expiresAt, CancellationToken ct);
}
