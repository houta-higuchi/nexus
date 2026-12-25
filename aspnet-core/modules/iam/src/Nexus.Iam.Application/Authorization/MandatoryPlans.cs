using System.Linq.Expressions;
using System.Text.Json;
using Nexus.Application.Authorization;
using Nexus.Iam.Roles;
using Volo.Abp.Authorization;
using Volo.Abp.DependencyInjection;

namespace Nexus.Iam.Authorization;

public sealed class MandatoryPlans : ITransientDependency
{
    private readonly MandatoryExecutor[] executors;

    public MandatoryPlans(IEnumerable<MandatoryExecutor> executors)
    {
        this.executors = executors.ToArray();
    }

    public Dictionary<string, MandatoryExecutor> Available(string application, string module, string resource,
        JsonElement manifest)
    {
        if (!manifest.TryGetProperty("executors", out var declared) ||
            !manifest.GetProperty("resources").EnumerateArray().Any(r =>
                r.GetProperty("code").GetString() == resource && r.GetProperty("classification").GetString() == "controlled"))
            return [];
        var names = declared.EnumerateArray().Select(x => x.GetString()!).ToHashSet(StringComparer.Ordinal);
        var actions = Actions(manifest, resource);
        return executors.Where(e => names.Contains(e.Name) && e.Matches(application, module, resource))
            .GroupBy(e => e.Name).Where(group => group.Count() == 1 && group.Single().Supports(actions))
            .ToDictionary(g => g.Key, g => g.Single());
    }

    private static string[] Actions(JsonElement manifest, string resource) =>
        manifest.GetProperty("apis").EnumerateArray().SelectMany(api => api.GetProperty("uses").EnumerateArray())
            .Where(use => use.GetProperty("resource").GetString() == resource)
            .Select(use => use.GetProperty("action").GetString()!).Distinct().ToArray();

    public Dictionary<string, Expression<Func<Guid, int, bool>>> Bind(string application, string module,
        JsonElement manifest, IEnumerable<MandatoryPolicy> policies)
    {
        var conditions = new Dictionary<string, Expression<Func<Guid, int, bool>>>();
        foreach (var policy in policies)
        {
            var choices = Available(application, module, policy.Resource, manifest);
            if (application != policy.Application || module != policy.Module ||
                !choices.TryGetValue(policy.Executor, out var executor))
                throw new AbpAuthorizationException();
            conditions.Add(policy.Resource, executor.Bind(policy.CompanyId, policy.MaximumLevel, Actions(manifest, policy.Resource)));
        }
        return conditions;
    }
}
