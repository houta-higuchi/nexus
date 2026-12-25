using System.Reflection;

namespace Nexus.Application.Contracts.Authorization;

// Local, trusted registration. Never bind a method, URL or row attributes from the request.
public interface IExplanationResource
{
    string GetApplication();
    string GetResource();
    MethodInfo GetVisibility();
    IReadOnlyList<MethodInfo> GetOperations();
    Task<ExplanationRow?> ResolveAsync(Guid? tenant, Guid manager, Guid subject, string record, CancellationToken ct);
}
