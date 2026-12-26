using System.Text.Json;

namespace Nexus.Iam.Authorization;

public interface IFileQaDelegationPolicy
{
    Task<bool> IsGrantTargetAsync(JsonElement target, Guid actor, CancellationToken ct);
    Task<(string Snapshot, JsonElement Subject, JsonElement Service)?> EvaluateAsync(Guid actor, Guid session,
        string presenter, Guid machine, string clientId, Guid roleId, JsonElement source, JsonElement target,
        JsonElement call, Guid chain, Guid decision, string executor, DateTimeOffset expiresAt, CancellationToken ct);
}
