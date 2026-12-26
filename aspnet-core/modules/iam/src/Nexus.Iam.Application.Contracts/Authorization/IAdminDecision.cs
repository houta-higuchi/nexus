using System.Reflection;
using Nexus.Application.Contracts.Authorization;

namespace Nexus.Iam.Authorization;

public interface IAdminDecision
{
    Task<IReadOnlySet<string>?> DecideAsync(Guid userId, OperationPermissionAttribute requirement,
        MethodInfo? contract, CancellationToken ct, Guid? organization = null);
}
