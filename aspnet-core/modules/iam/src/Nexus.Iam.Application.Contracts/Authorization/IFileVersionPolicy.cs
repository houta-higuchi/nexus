using System.Text.Json;

namespace Nexus.Iam.Authorization;

public interface IFileVersionPolicy
{
    Task<(string Snapshot, JsonElement[] Assignments, JsonElement[] Inspected)?> EvaluateAsync(Guid actor, string operation,
        string revision, string decisionId, string executor, bool gateway, JsonElement? target, string? clientId, CancellationToken ct,
        bool site = false, JsonElement? inspect = null);
}
