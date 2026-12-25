using System.Linq.Expressions;
using System.Text.Json;
using Nexus.Application.Authorization;
using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Manifests;
using Nexus.Iam.Roles;

namespace Nexus.Iam.Authorization;

internal sealed class RowGrants : HashSet<string>
{
    public readonly RowAuthorization Rows;

    private RowGrants(IEnumerable<string> grants, RowAuthorization rows) : base(grants, StringComparer.Ordinal)
    {
        Rows = rows;
    }

    public static RowGrants? Create(Guid actor, Guid? tenant, Guid? selected, HashSet<string> grants,
        JsonElement api, string operation, ResourceUseAttribute[] uses, List<RoleScope> sources,
        RowContext context, Dictionary<string, RowCondition> policies)
    {
        var features = RoleScope.Features(sources, selected).Keys
            .Where(key => key.StartsWith("IAM:", StringComparison.Ordinal))
            .Select(key => key[4..]).ToHashSet(StringComparer.Ordinal);
        if (!FeatureRule.Allows(api, operation, features)) return null;
        var plans = new Dictionary<(string, string, string), Expression<Func<Guid, Guid, bool>>>();
        var writes = new Dictionary<(string, string, string), string[]>();
        foreach (var use in uses)
        {
            var declared = api.GetProperty("uses").EnumerateArray().SingleOrDefault(u =>
                u.GetProperty("resource").GetString() == use.Resource && u.GetProperty("action").GetString() == use.Action
                && u.GetProperty("purpose").GetString() == use.Purpose);
            if (declared.ValueKind != JsonValueKind.Object ||
                !declared.TryGetProperty("contributingFeatures", out var contributors) ||
                !use.ContributingFeatures.ToHashSet().SetEquals(contributors.EnumerateArray().Select(c => c.GetString()!)))
                return null;
            var ceiling = declared.GetProperty("fieldCeiling");
            writes.Add((use.Resource, use.Action, use.Purpose), use.WriteFields
                .Where(field => ceiling.TryGetProperty(field, out var entry) &&
                    entry.GetProperty("permissions").EnumerateArray().Any(p => p.GetString() == "write")).ToArray());
            var ranges = use.ContributingFeatures.Where(features.Contains).ToDictionary(feature => feature,
                feature => Range(actor, selected, feature, RoleFeatures.ScopeKey(feature, operation, declared), sources, context, policies));
            var organization = Expression.Parameter(typeof(Guid), "organization");
            var owner = Expression.Parameter(typeof(Guid), "owner");
            var result = Evaluate(api.GetProperty("linkedFeatures"), features, ranges, organization, owner);
            plans.Add((use.Resource, use.Action, use.Purpose),
                Expression.Lambda<Func<Guid, Guid, bool>>(result.Rows, organization, owner));
        }
        return new RowGrants(grants, new RowAuthorization(actor, tenant, operation, plans, writes,
            selected ?? context.Primary, context.Organizations));
    }

    private static Expression<Func<Guid, Guid, bool>> Range(Guid actor, Guid? selected, string feature, string key,
        IEnumerable<RoleScope> sources, RowContext context, Dictionary<string, RowCondition> policies)
    {
        var conditions = new List<Expression<Func<Guid, Guid, bool>>>();
        var all = false;
        var self = false;
        var allowed = new HashSet<Guid>();
        var owned = new HashSet<Guid>();
        foreach (var source in sources)
        {
            var root = source.Organization;
            var scope = source.Range("IAM:" + feature, key);
            if (scope == null || selected != null && root.HasValue && root != selected) continue;
            switch (scope)
            {
                case "self" when (selected ?? root) is Guid personal: owned.Add(personal); break;
                case "self": self = true; break;
                case "organization" when root.HasValue: allowed.Add(root.Value); break;
                case "all" when root == null && selected == null: all = true; break;
                case "all" when selected.HasValue: allowed.Add(selected.Value); break;
                case "subtree" or "all" when root.HasValue:
                    if (selected.HasValue) allowed.Add(selected.Value);
                    else allowed.UnionWith(context.Subtree(root));
                    break;
                case string _ when policies.TryGetValue(scope, out var condition):
                    conditions.Add(condition.Bind(context, root));
                    break;
            }
        }
        var organizations = allowed.ToArray();
        var personalRows = owned.ToArray();
        Expression<Func<Guid, Guid, bool>> preset = (org, owner) => all || Enumerable.Contains(organizations, org)
            || owner == actor && (self || Enumerable.Contains(personalRows, org));
        if (conditions.Count == 0) return preset;
        var organization = preset.Parameters[0];
        var matches = conditions.Select(rule => (Expression)Expression.Invoke(rule, organization, preset.Parameters[1]))
            .Aggregate(Expression.OrElse);
        if (selected.HasValue)
            matches = Expression.AndAlso(Expression.Equal(organization, Expression.Constant(selected.Value)), matches);
        return Expression.Lambda<Func<Guid, Guid, bool>>(Expression.OrElse(preset.Body, matches), preset.Parameters);
    }

    // Preserve gate-only paths separately. They can satisfy a sibling's AND, never grant rows by themselves.
    private static (bool Gate, Expression Rows) Evaluate(JsonElement rule, HashSet<string> features,
        Dictionary<string, Expression<Func<Guid, Guid, bool>>> ranges, ParameterExpression org, ParameterExpression owner)
    {
        if (rule.ValueKind == JsonValueKind.String)
        {
            var feature = rule.GetString()!;
            if (ranges.TryGetValue(feature, out var range)) return (false, Expression.Invoke(range, org, owner));
            return (features.Contains(feature), Expression.Constant(false));
        }

        var and = rule.GetProperty("operator").GetString() == "and";
        var gate = and;
        Expression rows = Expression.Constant(false);
        foreach (var child in rule.GetProperty("children").EnumerateArray())
        {
            var branch = Evaluate(child, features, ranges, org, owner);
            if (!and || gate && branch.Gate) rows = Expression.OrElse(rows, branch.Rows);
            else if (gate) rows = branch.Rows;
            else if (!branch.Gate) rows = Expression.AndAlso(rows, branch.Rows);
            gate = and ? gate && branch.Gate : gate || branch.Gate;
        }
        return (gate, rows);
    }
}
