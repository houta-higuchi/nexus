using System.Reflection;
using System.Runtime.CompilerServices;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Authorization;

public interface IAdminOperationAccess : IAdminAccess
{
    Task<IReadOnlySet<string>> RequireEndpointAsync(MethodInfo action, Guid? target, CancellationToken ct);

    Task RequireOperationAsync<TContract>(CancellationToken ct, Guid? target = null,
        [CallerMemberName] string operation = "") where TContract : IApplicationService;
}
