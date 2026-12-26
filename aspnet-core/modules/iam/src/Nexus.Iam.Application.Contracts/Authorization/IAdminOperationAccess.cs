using System.Reflection;
using System.Runtime.CompilerServices;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Authorization;

public interface IAdminOperationAccess : IAdminAccess
{
    Task<IReadOnlySet<string>> RequireEndpointAsync(MethodInfo action, Guid? target, CancellationToken ct);

    Task<TResult> ExecuteEndpointAsync<TResult>(MethodInfo action, Guid? target, CancellationToken ct,
        Func<Task<TResult>> execute, Guid? organization = null);

    Task RequireOperationAsync<TContract>(CancellationToken ct, Guid? target = null,
        [CallerMemberName] string operation = "") where TContract : IApplicationService;
}
