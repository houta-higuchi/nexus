using System.Linq.Expressions;
using Volo.Abp.Authorization;

namespace Nexus.Application.Authorization;

public sealed class RowAuthorization
{
    private readonly Guid _actor;
    private readonly Guid? _tenant;
    private readonly string _operation;
    private readonly Dictionary<(string Resource, string Action, string Purpose), Expression<Func<Guid, Guid, bool>>> _plans;

    private readonly Dictionary<(string, string, string), HashSet<string>> _writes;
    private readonly Guid? _defaultOrganization;
    private readonly HashSet<Guid> _organizations;

    public RowAuthorization(Guid actor, Guid? tenant, string operation,
        Dictionary<(string Resource, string Action, string Purpose), Expression<Func<Guid, Guid, bool>>> plans,
        Dictionary<(string, string, string), string[]>? writes = null,
        Guid? defaultOrganization = null, IEnumerable<Guid>? organizations = null)
    {
        _writes = writes?.ToDictionary(p => p.Key, p => p.Value.ToHashSet(StringComparer.Ordinal)) ?? [];
        _defaultOrganization = defaultOrganization;
        _organizations = organizations?.ToHashSet() ?? [];
        _actor = actor;
        _tenant = tenant;
        _operation = operation;
        _plans = new Dictionary<(string, string, string), Expression<Func<Guid, Guid, bool>>>(plans);
    }

    public string Operation { get { return _operation; } }

    public IQueryable<T> Filter<T>(IQueryable<T> source, Guid? actor, Guid? tenant, string resource,
        Expression<Func<T, Guid>> organization, Expression<Func<T, Guid>> owner,
        string? action = null, string? purpose = null)
    {
        if (_actor != actor || _tenant != tenant) throw new AbpAuthorizationException();
        var matches = _plans.Where(p => p.Key.Resource == resource && (action == null || p.Key.Action == action)
            && (purpose == null || p.Key.Purpose == purpose)).Take(2).ToArray();
        if (matches.Length != 1) throw new AbpAuthorizationException();
        var row = Expression.Parameter(typeof(T), "row");
        var predicate = Expression.Invoke(matches[0].Value, Expression.Invoke(organization, row), Expression.Invoke(owner, row));
        return source.Where(Expression.Lambda<Func<T, bool>>(predicate, row));
    }

    public (Guid Organization, Guid Owner) Create(Guid? actor, Guid? tenant, string resource,
        IEnumerable<string> fields)
    {
        var organization = _defaultOrganization ?? throw new AbpAuthorizationException();
        RequireWrite(actor, tenant, (resource, "Create", "Target"), organization, _actor, fields);
        return (organization, _actor);
    }

    public IQueryable<T> Original<T>(IQueryable<T> source, Guid? actor, Guid? tenant, string resource,
        string action, Expression<Func<T, Guid>> organization, Expression<Func<T, Guid>> owner) =>
        Filter(source, actor, tenant, resource, organization, owner, action, action switch
        {
            "Edit" => "Save",
            "Transfer" => "Source",
            "Delete" => "Original",
            _ => throw new AbpAuthorizationException()
        });

    public void RequireChange(Guid? actor, Guid? tenant, string resource, string action,
        Guid originalOrganization, Guid originalOwner, Guid organization, Guid owner, IEnumerable<string> fields)
    {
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
