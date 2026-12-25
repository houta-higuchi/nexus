using System.Text.Json;

namespace Nexus.Iam.Machines;

public interface IMachinePolicy
{
    Task<(string Revision, JsonElement[] Apis)> RoutesAsync(string application, CancellationToken ct);
    Task<string?> EvaluateAsync(Guid machineId, string clientId, string application, string api, string operation,
        string stage, string revision, string decisionId, CancellationToken ct, Guid? taskId = null,
        (Guid Organization, string Device)? report = null);
}
