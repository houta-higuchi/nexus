using System.Linq.Expressions;
using Volo.Abp.Authorization;

namespace Nexus.Application.Authorization;

public sealed class RowAuthorization
{
    private readonly Dictionary<string, Expression<Func<Guid, int, bool>>> _mandatory;
    private readonly Dictionary<string, Func<Guid, int, bool>> _checks;
    private readonly Guid _actor;
    private readonly Guid? _tenant;
    private readonly string _operation;
    private readonly Dictionary<(string Resource, string Action, string Purpose), Expression<Func<Guid, Guid, bool>>> _plans;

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
        Dictionary<string, Expression<Func<Guid, int, bool>>>? mandatory = null)
    {
        _mandatory = mandatory?.ToDictionary() ?? [];
        _checks = _mandatory.ToDictionary(p => p.Key, p => p.Value.Compile(preferInterpretation: true));
        _writes = writes?.ToDictionary(p => p.Key, p => p.Value.ToHashSet(StringComparer.Ordinal)) ?? [];
        _defaultOrganization = defaultOrganization;
        _organizations = organizations?.ToHashSet() ?? [];
        _fields = fields?.ToDictionary() ?? [];
        _previews = previews?.ToDictionary(p => p.Key, p => p.Value.ToDictionary()) ?? [];
        _actor = actor;
        _tenant = tenant;
        _operation = operation;
        _plans = new Dictionary<(string, string, string), Expression<Func<Guid, Guid, bool>>>(plans);
    }

    public string Operation { get { return _operation; } }

    public (Dictionary<string, object?> Fields, string[] Actions) Project(Guid? actor, Guid? tenant,
        (string Resource, string Action, string Purpose) use, Guid organization, Guid owner,
        Dictionary<string, object?> values, (Guid Company, int Level)? security = null)
    {
        if (_actor != actor || _tenant != tenant || !_fields.TryGetValue(use, out var plan))
            throw new AbpAuthorizationException();
        RequireMandatory(use.Resource, security);
        var visible = plan.Project(organization, owner, values);
        var actions = _previews.TryGetValue(use, out var previews)
            ? previews.Where(p => p.Value(organization, owner)).Select(p => p.Key).ToArray() : [];
        return (visible, actions);
    }

    public IQueryable<T> Filter<T>(IQueryable<T> source, Guid? actor, Guid? tenant, string resource,
        Expression<Func<T, Guid>> organization, Expression<Func<T, Guid>> owner,
        string? action = null, string? purpose = null,
        Expression<Func<T, Guid>>? company = null, Expression<Func<T, int>>? level = null)
    {
        if (_actor != actor || _tenant != tenant) throw new AbpAuthorizationException();
        var matches = _plans.Where(p => p.Key.Resource == resource && (action == null || p.Key.Action == action)
            && (purpose == null || p.Key.Purpose == purpose)).Take(2).ToArray();
        if (matches.Length != 1) throw new AbpAuthorizationException();
        var row = Expression.Parameter(typeof(T), "row");
        Expression predicate = Expression.Invoke(matches[0].Value, Expression.Invoke(organization, row), Expression.Invoke(owner, row));
        if (_mandatory.TryGetValue(resource, out var boundary))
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
            !_writes.TryGetValue(use, out var allowed) || !allowed.IsSupersetOf(fields) ||
            !_plans.TryGetValue(use, out var plan) || !plan.Compile()(organization, owner))
            throw new AbpAuthorizationException();
    }
}
