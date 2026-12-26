using System.Text.Json;

namespace Nexus.Iam.Authorization;

public interface ISourceMachinePolicy
{
    Task<(string Snapshot, JsonElement[] Assignments)?> TaskAsync(Guid actor, string clientId,
        string application, string operation, string revision, string decisionId, string executor, Guid taskId, CancellationToken ct);

    Task<(string Snapshot, JsonElement[] Assignments, string AuthorizationVersion)?> EvaluateAsync(Guid actor,
        string clientId, string operation, string revision, string decisionId, string executor, CancellationToken ct);
}
