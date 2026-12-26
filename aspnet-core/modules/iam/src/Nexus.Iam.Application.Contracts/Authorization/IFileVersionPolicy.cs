using System.Text.Json;

namespace Nexus.Iam.Authorization;

public interface IFileVersionPolicy
{
    Task<(string Snapshot, JsonElement[] Assignments)?> EvaluateAsync(Guid actor, string operation,
        string revision, string decisionId, string executor, CancellationToken ct);
}
