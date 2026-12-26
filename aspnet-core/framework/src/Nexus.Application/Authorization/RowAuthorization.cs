using System.Linq.Expressions;
using System.Reflection;
using Nexus.Domain.Shared.Authorization;
using Volo.Abp.Authorization;

namespace Nexus.Application.Authorization;

public sealed class RowAuthorization
{
    private readonly Dictionary<(string, string, string), Expression<Func<Guid, Guid, Guid, bool, bool>>> _projectPlans;
    private readonly Dictionary<(string, string, string, string), FieldPlan> _previewFields;
    private readonly Dictionary<string, Expression<Func<Guid, int, bool>>> _mandatory;
    private readonly Dictionary<string, Func<Guid, int, bool>> _checks;
    private readonly Dictionary<string, string> _parents;
    private readonly Dictionary<(string, string, string), Func<Guid, Guid, bool>> _parentRanges;
    private readonly Guid _actor;
    private readonly Guid? _tenant;
    private readonly string _operation;
    private readonly Dictionary<(string Resource, string Action, string Purpose), Expression<Func<Guid, Guid, bool>>> _plans;

    private readonly Dictionary<(string, string, string, string), Expression<Func<Guid, Guid, bool>>> _filters;
    private readonly Dictionary<(string, string, string), HashSet<string>> _writes;
    private readonly Guid? _defaultOrganization;
    private readonly HashSet<Guid> _organizations;

    private readonly Dictionary<(string, string, string), FieldPlan> _fields;
    private readonly Dictionary<(string, string, string), Dictionary<string, Func<Guid, Guid, bool>>> _previews;

    public RowAuthorization(Guid actor, Guid? tenant, string operation,
        Dictionary<(string Resource, string Action, string Purpose), Expression<Func<Guid, Guid, bool>>> plans,
        Dictionary<(string, string, string), string[]>? writes = null,
        Guid? defaultOrganization = null, IEnumerable<Guid>? organizations = null,
        Dictionary<(string, string, string), FieldPlan>? fields = null,
        Dictionary<(string, string, string), Dictionary<string, Func<Guid, Guid, bool>>>? previews = null,
        Dictionary<string, string>? parents = null,
        Dictionary<string, Expression<Func<Guid, int, bool>>>? mandatory = null,
        Dictionary<(string, string, string, string), FieldPlan>? previewFields = null,
        Dictionary<(string, string, string), Expression<Func<Guid, Guid, Guid, bool, bool>>>? projectPlans = null,
        Dictionary<(string, string, string, string), Expression<Func<Guid, Guid, bool>>>? filters = null)
    {
        _filters = filters?.ToDictionary() ?? [];
        _projectPlans = projectPlans?.ToDictionary() ?? [];
        _previewFields = previewFields?.ToDictionary() ?? [];
        _mandatory = mandatory?.ToDictionary() ?? [];
        _checks = _mandatory.ToDictionary(p => p.Key, p => p.Value.Compile(preferInterpretation: true));
        _parents = parents?.ToDictionary() ?? [];
        _writes = writes?.ToDictionary(p => p.Key, p => p.Value.ToHashSet(StringComparer.Ordinal)) ?? [];
        _defaultOrganization = defaultOrganization;
        _organizations = organizations?.ToHashSet() ?? [];
        _fields = fields?.ToDictionary() ?? [];
        _previews = previews?.ToDictionary(p => p.Key, p => p.Value.ToDictionary()) ?? [];
        _actor = actor;
        _tenant = tenant;
        _operation = operation;
        _plans = new Dictionary<(string, string, string), Expression<Func<Guid, Guid, bool>>>(plans);
        _parentRanges = new Dictionary<(string, string, string), Func<Guid, Guid, bool>>();
        foreach (var use in _plans.Keys)
        {
            if (_parents.TryGetValue(use.Resource, out var parent) && !_parents.ContainsKey(parent) &&
                _plans.TryGetValue((parent, use.Action, use.Purpose), out var range))
                _parentRanges.Add(use, range.Compile(preferInterpretation: true));
        }
    }

    public string Operation { get { return _operation; } }

    public (Dictionary<string, object?> Fields, string[] Actions) Project(Guid? actor, Guid? tenant,
        (string Resource, string Action, string Purpose) use, Guid organization, Guid owner,
        Dictionary<string, object?> values, (Guid Company, int Level)? security = null,
        (Guid Id, bool Member)? project = null, IReadOnlyDictionary<string, string[]>? derived = null,
        IReadOnlyDictionary<string, string>? aliases = null, IDictionary<string, string?>? exportMasks = null)
    {
        var plan = Fields(actor, tenant, use, organization, owner, security, project);
        var visible = use.Action == "Export"
            ? plan.Export(organization, owner, values, project.GetValueOrDefault(), derived, exportMasks)
            : plan.Project(organization, owner, values, project.GetValueOrDefault(), derived);
        if (aliases != null) visible = Reshape(values, visible, aliases);
        var actions = _previews.TryGetValue(use, out var previews)
            ? previews.Where(p => p.Value(organization, owner)).Select(p => p.Key).ToArray() : [];
        return (visible, actions);
    }

    public bool CanQuery(Guid? actor, Guid? tenant, (string Resource, string Action, string Purpose) use,
        Guid organization, Guid owner, string field, string permission, (Guid Company, int Level)? security = null,
        (Guid Id, bool Member)? project = null, IReadOnlyDictionary<string, string[]>? derived = null) =>
        use.Action == "Read" && Fields(actor, tenant, use, organization, owner, security, project)
            .CanQuery(organization, owner, field, permission, project.GetValueOrDefault(), derived);

    private FieldPlan Fields(Guid? actor, Guid? tenant, (string Resource, string Action, string Purpose) use,
        Guid organization, Guid owner, (Guid Company, int Level)? security, (Guid Id, bool Member)? project)
    {
        if (_actor != actor || _tenant != tenant || !_fields.TryGetValue(use, out var plan))
            throw new AbpAuthorizationException();
        RequireMandatory(use.Resource, security);
        if (_parents.TryGetValue(use.Resource, out var parent))
        {
            RequireMandatory(parent, security);
            if (!_parentRanges.TryGetValue(use, out var range) || !range(organization, owner))
                throw new AbpAuthorizationException();
        }
        if (_projectPlans.ContainsKey(use) && project == null) throw new AbpAuthorizationException();
        return plan;
    }

    // Paths belong to the trusted projection. Only copy already protected scalar values.
    private static Dictionary<string, object?> Reshape(Dictionary<string, object?> inputs,
        Dictionary<string, object?> visible, IReadOnlyDictionary<string, string> aliases)
    {
        var result = new Dictionary<string, object?>();
        foreach (var (path, source) in aliases)
        {
            var parts = path.Split('.');
            if (parts.Any(string.IsNullOrWhiteSpace) || string.IsNullOrWhiteSpace(source) || !inputs.ContainsKey(source))
                throw new AbpAuthorizationException();
            if (!visible.TryGetValue(source, out var value)) continue;
            var target = result;
            foreach (var part in parts[..^1])
            {
                if (!target.TryGetValue(part, out var nested))
                    target.Add(part, nested = new Dictionary<string, object?>());
                target = nested as Dictionary<string, object?> ?? throw new AbpAuthorizationException();
            }
            if (!target.TryAdd(parts[^1], value)) throw new AbpAuthorizationException();
        }
        return result;
    }

    // For repositories that project organizational ownership separately from the entity.
    public Expression<Func<Guid, Guid, bool>> Predicate(Guid? actor, Guid? tenant,
        (string Resource, string Action, string Purpose) use, string? filterField = null)
    {
        if (_actor != actor || _tenant != tenant || _parents.ContainsKey(use.Resource) ||
            _mandatory.ContainsKey(use.Resource) || _projectPlans.ContainsKey(use) || !_plans.TryGetValue(use, out var plan))
            throw new AbpAuthorizationException();
        if (filterField == null) return plan;
        if (!_filters.TryGetValue((use.Resource, use.Action, use.Purpose, filterField), out var filter))
            return (_, _) => false;
        // Both expressions are bound against the same row. Do not rebind its parameters inside a nested lambda.
        if (!plan.Parameters.SequenceEqual(filter.Parameters)) throw new AbpAuthorizationException();
        return Expression.Lambda<Func<Guid, Guid, bool>>(Expression.AndAlso(plan.Body, filter.Body), plan.Parameters);
    }

    public (string[] Masked, string[] Writable) Describe(Guid? actor, Guid? tenant,
        (string Resource, string Action, string Purpose) use, Guid organization, Guid owner,
        IEnumerable<string> fields, string operation, (Guid Id, bool Member)? project = null)
    {
        if (_actor != actor || _tenant != tenant || !_fields.TryGetValue(use, out var reads))
            throw new AbpAuthorizationException();
        if (_projectPlans.ContainsKey(use) && project == null) throw new AbpAuthorizationException();
        var masked = fields.Where(field => reads.IsMasked(organization, owner, field, project.GetValueOrDefault())).ToArray();
        if (!_organizations.Contains(organization) ||
            !_previews.TryGetValue(use, out var hints) || !hints.TryGetValue(operation, out var matches) ||
            !matches(organization, owner) ||
            !_previewFields.TryGetValue((use.Resource, use.Action, use.Purpose, operation), out var writes))
            return (masked, []);
        return (masked, fields.Where(field => writes.CanWrite(organization, owner, field)).ToArray());
    }

    public IQueryable<T> Filter<T>(IQueryable<T> source, Guid? actor, Guid? tenant, string resource,
        Expression<Func<T, Guid>> organization, Expression<Func<T, Guid>> owner,
        string? action = null, string? purpose = null,
        Expression<Func<T, Guid>>? company = null, Expression<Func<T, int>>? level = null,
        Expression<Func<T, Guid>>? project = null, Expression<Func<T, bool>>? projectMember = null)
    {
        if (_actor != actor || _tenant != tenant || _parents.ContainsKey(resource) ||
            typeof(T).GetCustomAttribute<PermissionResourceAttribute>() is { } mapping &&
            (mapping.Code != resource || mapping.Parent != null))
            throw new AbpAuthorizationException();
        var matches = _plans.Where(p => p.Key.Resource == resource && (action == null || p.Key.Action == action)
            && (purpose == null || p.Key.Purpose == purpose)).Take(2).ToArray();
        if (matches.Length != 1) throw new AbpAuthorizationException();
        return Apply(source, matches[0].Value, organization, owner, _mandatory.GetValueOrDefault(resource), company, level,
            _projectPlans.GetValueOrDefault(matches[0].Key), project, projectMember);
    }

    public IQueryable<TResult> FilterInherited<TChild, TParent, TResult>(
        IQueryable<TChild> children, IQueryable<TParent> parents, Guid? actor, Guid? tenant,
        (string Resource, string Action, string Purpose) use,
        Expression<Func<TParent, Guid>> organization, Expression<Func<TParent, Guid>> owner,
        Expression<Func<TChild, TParent, TResult>> select,
        Expression<Func<TParent, Guid>>? company = null, Expression<Func<TParent, int>>? level = null)
    {
        var child = typeof(TChild).GetCustomAttribute<PermissionResourceAttribute>();
        var parent = typeof(TParent).GetCustomAttribute<PermissionResourceAttribute>();
        if (child?.Code != use.Resource || child is not { ForeignKey: not null, ParentKey: not null } ||
            !_parents.TryGetValue(use.Resource, out var expected) || child.Parent != expected ||
            parent?.Code != expected || !_plans.TryGetValue(use, out var scope))
            throw new AbpAuthorizationException();

        // Only the actual parent supplies ownership. Both uses can narrow the parent query.
        var visible = Filter(parents, actor, tenant, expected, organization, owner, use.Action, use.Purpose, company, level);
        visible = Apply(visible, scope, organization, owner, _mandatory.GetValueOrDefault(use.Resource), company, level);
        var item = Expression.Parameter(typeof(TChild), "item");
        var root = Expression.Parameter(typeof(TParent), "parent");
        var key = Expression.Property(item, child.ForeignKey);
        var parentKey = Expression.Property(root, child.ParentKey);
        var join = Expression.Call(typeof(Queryable), nameof(Queryable.Join),
            [typeof(TChild), typeof(TParent), key.Type, typeof(TResult)],
            children.Expression, visible.Expression, Expression.Lambda(key, item),
            Expression.Lambda(key.Type == parentKey.Type ? parentKey : Expression.Convert(parentKey, key.Type), root), select);
        return children.Provider.CreateQuery<TResult>(join);
    }

    private static IQueryable<T> Apply<T>(IQueryable<T> source, Expression<Func<Guid, Guid, bool>> plan,
        Expression<Func<T, Guid>> organization, Expression<Func<T, Guid>> owner,
        Expression<Func<Guid, int, bool>>? boundary = null, Expression<Func<T, Guid>>? company = null,
        Expression<Func<T, int>>? level = null,
        Expression<Func<Guid, Guid, Guid, bool, bool>>? related = null,
        Expression<Func<T, Guid>>? project = null, Expression<Func<T, bool>>? projectMember = null)
    {
        var row = Expression.Parameter(typeof(T), "row");
        Expression predicate = Expression.Invoke(plan, Expression.Invoke(organization, row), Expression.Invoke(owner, row));
        if (related != null)
        {
            if (project == null || projectMember == null) throw new AbpAuthorizationException();
            predicate = Expression.Invoke(related, Expression.Invoke(organization, row), Expression.Invoke(owner, row),
                Expression.Invoke(project, row), Expression.Invoke(projectMember, row));
        }
        if (boundary != null)
        {
            if (company == null || level == null) throw new AbpAuthorizationException();
            predicate = Expression.AndAlso(predicate,
                Expression.Invoke(boundary, Expression.Invoke(company, row), Expression.Invoke(level, row)));
        }
        return source.Where(Expression.Lambda<Func<T, bool>>(predicate, row));
    }

    public (Guid Organization, Guid Owner) Create(Guid? actor, Guid? tenant, string resource,
        IEnumerable<string> fields, Func<Guid, (Guid Company, int Level)>? security = null)
    {
        var organization = _defaultOrganization ?? throw new AbpAuthorizationException();
        RequireMandatory(resource, security?.Invoke(organization));
        RequireWrite(actor, tenant, (resource, "Create", "Target"), organization, _actor, fields);
        return (organization, _actor);
    }

    public IQueryable<T> Original<T>(IQueryable<T> source, Guid? actor, Guid? tenant, string resource,
        string action, Expression<Func<T, Guid>> organization, Expression<Func<T, Guid>> owner,
        Expression<Func<T, Guid>>? company = null, Expression<Func<T, int>>? level = null) =>
        Filter(source, actor, tenant, resource, organization, owner, action, action switch
        {
            "Edit" => "Save",
            "Transfer" => "Source",
            "Delete" => "Original",
            _ => throw new AbpAuthorizationException()
        }, company, level);

    private void RequireMandatory(string resource, (Guid Company, int Level)? security)
    {
        if (_checks.TryGetValue(resource, out var check) &&
            (security is not { } value || !check(value.Company, value.Level)))
            throw new AbpAuthorizationException();
    }

    public void RequireChange(Guid? actor, Guid? tenant, string resource, string action,
        Guid originalOrganization, Guid originalOwner, Guid organization, Guid owner, IEnumerable<string> fields,
        (Guid Company, int Level)? original = null, (Guid Company, int Level)? proposed = null)
    {
        RequireMandatory(resource, original);
        RequireMandatory(resource, proposed);
        if (owner != originalOwner) throw new AbpAuthorizationException();
        if (action == "Transfer")
        {
            RequireWrite(actor, tenant, (resource, "Transfer", "Source"), originalOrganization, owner, []);
            RequireWrite(actor, tenant, (resource, "Transfer", "Target"), organization, owner, fields);
            return;
        }
        if (action != "Edit" || organization != originalOrganization)
            throw new AbpAuthorizationException();
        RequireWrite(actor, tenant, (resource, "Edit", "Save"), organization, owner, fields);
    }

    private void RequireWrite(Guid? actor, Guid? tenant, (string, string, string) use, Guid organization,
        Guid owner, IEnumerable<string> fields)
    {
        if (actor != _actor || tenant != _tenant || !_organizations.Contains(organization) ||
            _parents.ContainsKey(use.Item1) || !_writes.TryGetValue(use, out var allowed) || !allowed.IsSupersetOf(fields) ||
            use.Item2 == "Edit" && _fields.TryGetValue(use, out var permissions) &&
                fields.Any(field => !permissions.CanWrite(organization, owner, field)) ||
            !_plans.TryGetValue(use, out var plan) || !plan.Compile()(organization, owner))
            throw new AbpAuthorizationException();
    }
}
