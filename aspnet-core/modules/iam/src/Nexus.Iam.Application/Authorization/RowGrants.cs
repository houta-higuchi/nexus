using System.Linq.Expressions;
using System.Text.Json;
using Nexus.Application.Authorization;
using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Manifests;
using Nexus.Iam.Roles;
using Volo.Abp.Authorization;

namespace Nexus.Iam.Authorization;

internal sealed class RowGrants : HashSet<string>, IAdminReadPlan
{
    public readonly RowAuthorization Rows;

    private readonly Func<IReadOnlySet<string>, JsonElement>? readPlan;

    public JsonElement RequireReadPlan(IReadOnlySet<string> capabilities) =>
        readPlan?.Invoke(capabilities) ?? throw new AbpAuthorizationException();

    private RowGrants(IEnumerable<string> grants, RowAuthorization rows,
        Func<IReadOnlySet<string>, JsonElement>? readPlan) : base(grants, StringComparer.Ordinal)
    {
        Rows = rows;
        this.readPlan = readPlan;
    }

    public static RowGrants? Create(Guid actor, Guid? tenant, Guid? selected, HashSet<string> grants,
        JsonElement module, JsonElement api, string operation, ResourceUseAttribute[] uses, List<RoleScope> sources,
        RowContext context, Dictionary<string, RowCondition> policies,
        Dictionary<string, Expression<Func<Guid, int, bool>>> mandatory, bool requireOwnership)
    {
        var features = RoleScope.Features(sources, selected).Keys
            .Where(key => key.StartsWith("IAM:", StringComparison.Ordinal))
            .Select(key => key[4..]).ToHashSet(StringComparer.Ordinal);
        if (!FeatureRule.Allows(api, operation, features)) return null;
        var plans = new Dictionary<(string, string, string), Expression<Func<Guid, Guid, bool>>>();
        var filters = new Dictionary<(string, string, string, string), Expression<Func<Guid, Guid, bool>>>();
        var projectPlans = new Dictionary<(string, string, string), Expression<Func<Guid, Guid, Guid, bool, bool>>>();
        var writes = new Dictionary<(string, string, string), string[]>();
        var fields = new Dictionary<(string, string, string), FieldPlan>();
        var previewFields = new Dictionary<(string, string, string, string), FieldPlan>();
        var previews = new Dictionary<(string, string, string), Dictionary<string, Func<Guid, Guid, bool>>>();
        Func<IReadOnlySet<string>, JsonElement>? describe = null;
        foreach (var use in uses)
        {
            var declared = api.GetProperty("uses").EnumerateArray().SingleOrDefault(u =>
                u.GetProperty("resource").GetString() == use.Resource && u.GetProperty("action").GetString() == use.Action
                && u.GetProperty("purpose").GetString() == use.Purpose);
            if (declared.ValueKind != JsonValueKind.Object ||
                !declared.TryGetProperty("contributingFeatures", out var contributors) ||
                !use.ContributingFeatures.ToHashSet().SetEquals(contributors.EnumerateArray().Select(c => c.GetString()!)))
                return null;
            writes.Add((use.Resource, use.Action, use.Purpose),
                use.WriteFields.Where(field => RoleFeatures.Allows(declared, field, "write")).ToArray());
            var key = (use.Resource, use.Action, use.Purpose);
            var plan = Compile(api, declared, use.ReadFields, use);
            plans.Add(key, plan.Rows);
            if (plan.Related != null) projectPlans.Add(key, plan.Related);
            fields.Add(key, plan.Fields);
            if (!declared.TryGetProperty("previewOperations", out var operations)) continue;
            var hints = new Dictionary<string, Func<Guid, Guid, bool>>();
            previews.Add(key, hints);
            foreach (var name in use.PreviewOperations.Intersect(operations.EnumerateArray().Select(x => x.GetString()!)))
            {
                var target = module.GetProperty("apis").EnumerateArray()
                    .SingleOrDefault(x => x.GetProperty("operation").GetString() == name);
                if (!FeatureRule.Allows(target, name, features)) continue;
                var candidates = target.GetProperty("uses").EnumerateArray().Where(u =>
                    u.GetProperty("resource").GetString() == use.Resource &&
                    u.GetProperty("purpose").GetString() != "Visibility").ToArray();
                if (candidates.Length == 1 && candidates[0].TryGetProperty("contributingFeatures", out _))
                {
                    var preview = Compile(target, candidates[0], []);
                    var matches = preview.Rows.Compile(preferInterpretation: true);
                    var visibility = target.GetProperty("uses").EnumerateArray().SingleOrDefault(u =>
                        u.GetProperty("resource").GetString() == use.Resource &&
                        u.GetProperty("purpose").GetString() == "Visibility");
                    var visible = visibility.ValueKind == JsonValueKind.Object
                        ? Compile(target, visibility, []).Rows.Compile(preferInterpretation: true) : null;
                    hints[name] = (org, owner) => matches(org, owner) && (visible == null || visible(org, owner));
                    previewFields.Add((use.Resource, use.Action, use.Purpose, name), preview.Fields);
                }
            }
        }
        var parents = module.GetProperty("resources").EnumerateArray()
            .Where(r => r.GetProperty("classification").GetString() == "inherited")
            .ToDictionary(r => r.GetProperty("code").GetString()!, r => r.GetProperty("parent").GetString()!);
        return new RowGrants(grants, new RowAuthorization(actor, tenant, operation, plans, writes,
            selected ?? context.Primary, context.Organizations, fields, previews, parents: parents, mandatory: mandatory,
            previewFields: previewFields, projectPlans: projectPlans, filters: filters), describe);

        (Expression<Func<Guid, Guid, bool>> Rows, FieldPlan Fields, Expression<Func<Guid, Guid, Guid, bool, bool>>? Related) Compile(JsonElement target,
            JsonElement declared, string[] readFields, ResourceUseAttribute? mapping = null)
        {
            var ranges = new Dictionary<string, Expression<Func<Guid, Guid, Guid, bool, bool>>>();
            var filterRanges = new Dictionary<(string Field, bool Plain), Dictionary<string,
                Expression<Func<Guid, Guid, Guid, bool, bool>>>>();
            var needsProject = false;
            var reads = new Dictionary<string, FieldPlan>();
            var definitions = RoleFeatures.Fields(module, declared).ToArray();
            var readable = definitions.Where(f => readFields.Contains(f.Code)).ToArray();
            var exportable = readable.Where(f => declared.GetProperty("action").GetString() == "Export" &&
                mapping?.ExportFields.Contains(f.Code) == true && RoleFeatures.Allows(declared, f.Code, "export")).ToArray();
            var queries = mapping?.Action == "Read"
                ? readable.SelectMany(f => new[]
                {
                    ("filter", mapping.FilterFields), ("sort", mapping.SortFields), ("aggregate", mapping.AggregateFields)
                }.Where(p => p.Item2.Contains(f.Code) && RoleFeatures.Allows(declared, f.Code, p.Item1))
                    .Select(p => (f.Code, f.Classification, Permission: p.Item1))).ToArray()
                : [];
            foreach (var query in queries.Where(q => q.Permission == "filter"))
            {
                filterRanges[(query.Code, true)] = [];
                filterRanges[(query.Code, false)] = [];
            }
            var editable = definitions.Where(f => declared.GetProperty("action").GetString() == "Edit" &&
                RoleFeatures.Allows(declared, f.Code, "write")).ToArray();
            foreach (var item in declared.GetProperty("contributingFeatures").EnumerateArray())
            {
                var feature = item.GetString()!;
                if (!features.Contains(feature)) continue;
                var scope = RoleFeatures.ScopeKey(feature, target.GetProperty("operation").GetString()!, declared);
                var matches = sources.Where(s => s.Range("IAM:" + feature, scope) != null).ToArray();
                foreach (var source in matches)
                {
                    if (!policies.TryGetValue(source.Range("IAM:" + feature, scope)!, out var condition)) continue;
                    if (condition.RequiresMembership)
                    {
                        var resource = module.GetProperty("resources").EnumerateArray().Single(r =>
                            r.GetProperty("code").GetString() == declared.GetProperty("resource").GetString());
                        if (!BusinessOptions.MemberDeclared(resource)) throw new AbpAuthorizationException();
                    }
                    needsProject |= condition.RequiresProject;
                }
                ranges.Add(feature, Range(actor, selected, feature, scope, matches, context, policies));
                foreach (var ((field, plain), byFeature) in filterRanges)
                {
                    var definition = readable.Single(f => f.Code == field);
                    var key = RoleFeatures.FieldKey(scope, field);
                    var allowed = matches.Where(source => plain
                        ? FieldRead.For(definition.Classification, definition.Ceiling,
                            source.Range("IAM:" + feature, key), definition.Mask).Describe().Read == "plain"
                        : definition.Classification == "ordinary" || source.Range("IAM:" + feature, key + "/filter") == "filter");
                    byFeature[feature] = Range(actor, selected, feature, scope, allowed, context, policies);
                }
                var plan = FieldPlan.Empty;
                foreach (var source in matches)
                {
                    if (readable.Length == 0 && editable.Length == 0) break;
                    // Keep each grant paired with its own range, including personal and subtree limits.
                    var predicate = Range(actor, selected, feature, scope, [source], context, policies).Compile(preferInterpretation: true);
                    var grantsForSource = readable.ToDictionary(f => f.Code, f => FieldRead.For(
                        f.Classification, f.Ceiling, source.Range("IAM:" + feature, RoleFeatures.FieldKey(scope, f.Code)), f.Mask));
                    // Export only a complete single-source Read. Never replace local-only limits with "all".
                    if (uses.Length == 1 && api.GetProperty("uses").GetArrayLength() == 1 &&
                        target.GetProperty("operation").GetString() == operation && target.GetProperty("code").GetString() == operation &&
                        declared.GetProperty("action").GetString() == "Read" &&
                        target.GetProperty("linkedFeatures").ValueKind == JsonValueKind.String &&
                        target.GetProperty("linkedFeatures").GetString() == feature && matches.Length == 1 &&
                        !requireOwnership && selected == null && tenant == null && mandatory.Count == 0 &&
                        source.Organization is Guid assignment &&
                        policies.TryGetValue(source.Range("IAM:" + feature, scope)!, out var policy))
                    {
                        describe = capabilities => ServiceReadPlan.Bind(module, declared, grantsForSource, policy,
                            context, assignment, capabilities);
                    }
                    bool Granted(string code, string classification, string capability) => classification == "ordinary" ||
                        classification is "controlled" or "sensitive" &&
                        source.Range("IAM:" + feature, RoleFeatures.FieldKey(scope, code) + "/" + capability) == capability;
                    var writable = editable.Where(f => Granted(f.Code, f.Classification, "write"));
                    var exports = exportable.Where(f => Granted(f.Code, f.Classification, "export"));
                    plan = plan.Union(new FieldPlan(predicate, grantsForSource,
                        writable.Select(f => f.Code), exports.Select(f => f.Code),
                        queries.Where(q => Granted(q.Code, q.Classification, q.Permission))
                            .Select(q => (q.Code, q.Permission))));
                }
                reads.Add(feature, plan);
            }
            var organization = Expression.Parameter(typeof(Guid), "organization");
            var owner = Expression.Parameter(typeof(Guid), "owner");
            var project = Expression.Parameter(typeof(Guid), "project");
            var member = Expression.Parameter(typeof(bool), "member");
            var result = Evaluate(target.GetProperty("linkedFeatures"), features, ranges, reads, organization, owner,
                needsProject ? project : Expression.Constant(Guid.Empty), needsProject ? member : Expression.Constant(false));
            if (!needsProject && mapping != null)
                foreach (var (field, _) in filterRanges.Keys.Where(k => k.Plain))
                {
                    // Independent grants can contribute plaintext and filter rights on the same row.
                    Expression Allowed(bool plain) => Evaluate(target.GetProperty("linkedFeatures"), features,
                        filterRanges[(field, plain)], reads, organization, owner,
                        Expression.Constant(Guid.Empty), Expression.Constant(false)).Rows;
                    filters[(mapping.Resource, mapping.Action, mapping.Purpose, field)] =
                        Expression.Lambda<Func<Guid, Guid, bool>>(Expression.AndAlso(Allowed(true), Allowed(false)), organization, owner);
                }
            var rows = result.Rows;
            if (requireOwnership)
            {
                var valid = context.Organizations.ToArray();
                // Keep the expression interpretable for row previews as well as translatable by EF.
                Expression<Func<Guid, bool>> assigned = id => Enumerable.Contains(valid, id);
                rows = Expression.AndAlso(Expression.Invoke(assigned, organization), rows);
            }
            if (!needsProject)
                return (Expression.Lambda<Func<Guid, Guid, bool>>(rows, organization, owner), result.Fields, null);

            // Paths without a project adapter (legacy predicates, writes and previews) cannot inherit this grant.
            var related = Expression.Lambda<Func<Guid, Guid, Guid, bool, bool>>(rows, organization, owner, project, member);
            return ((_, _) => false, result.Fields, related);
        }
    }

    internal static Expression<Func<Guid, Guid, Guid, bool, bool>> Range(Guid actor, Guid? selected, string feature, string key,
        IEnumerable<RoleScope> sources, RowContext context, Dictionary<string, RowCondition> policies)
    {
        var conditions = new List<Expression<Func<Guid, Guid, Guid, bool, bool>>>();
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
                    conditions.Add(condition.BindProject(context, root));
                    break;
            }
        }
        var organizations = allowed.ToArray();
        var personalRows = owned.ToArray();
        Expression<Func<Guid, Guid, Guid, bool, bool>> preset = (org, owner, _, _) => all || Enumerable.Contains(organizations, org)
            || owner == actor && (self || Enumerable.Contains(personalRows, org));
        if (conditions.Count == 0) return preset;
        var organization = preset.Parameters[0];
        var matches = conditions.Select(rule => (Expression)Expression.Invoke(rule, preset.Parameters))
            .Aggregate(Expression.OrElse);
        if (selected.HasValue)
            matches = Expression.AndAlso(Expression.Equal(organization, Expression.Constant(selected.Value)), matches);
        return Expression.Lambda<Func<Guid, Guid, Guid, bool, bool>>(Expression.OrElse(preset.Body, matches), preset.Parameters);
    }

    // Preserve gate-only paths separately. They can satisfy a sibling's AND, never grant rows by themselves.
    private static (bool Gate, Expression Rows, FieldPlan Fields) Evaluate(JsonElement rule, HashSet<string> features,
        Dictionary<string, Expression<Func<Guid, Guid, Guid, bool, bool>>> ranges, Dictionary<string, FieldPlan> reads,
        params Expression[] row)
    {
        if (rule.ValueKind == JsonValueKind.String)
        {
            var feature = rule.GetString()!;
            if (ranges.TryGetValue(feature, out var range)) return (false, Expression.Invoke(range, row), reads[feature]);
            return (features.Contains(feature), Expression.Constant(false), FieldPlan.Empty);
        }

        var and = rule.GetProperty("operator").GetString() == "and";
        var gate = and;
        var fields = FieldPlan.Empty;
        Expression rows = Expression.Constant(false);
        foreach (var child in rule.GetProperty("children").EnumerateArray())
        {
            var branch = Evaluate(child, features, ranges, reads, row);
            if (!and || gate && branch.Gate) fields = fields.Union(branch.Fields);
            else if (gate) fields = branch.Fields;
            else if (!branch.Gate) fields = fields.Intersect(branch.Fields);
            if (!and || gate && branch.Gate) rows = Expression.OrElse(rows, branch.Rows);
            else if (gate) rows = branch.Rows;
            else if (!branch.Gate) rows = Expression.AndAlso(rows, branch.Rows);
            gate = and ? gate && branch.Gate : gate || branch.Gate;
        }
        return (gate, rows, fields);
    }
}
