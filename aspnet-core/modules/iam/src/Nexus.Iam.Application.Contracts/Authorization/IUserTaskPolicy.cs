namespace Nexus.Iam.Authorization;

public interface IUserTaskPolicy
{
    Task<string?> EvaluateAsync(Guid actor, Guid? taskId, string source, string worker, string application, string api,
        string operation, string stage, string revision, string decisionId, CancellationToken ct);
}
