using System.Linq.Expressions;
using Volo.Abp.Authorization;

namespace Nexus.Application.Authorization;

public sealed class RowAuthorization
{
    private readonly Guid _actor;
    private readonly Guid? _tenant;
    private readonly string _operation;
    private readonly Dictionary<(string Resource, string Action, string Purpose), Expression<Func<Guid, Guid, bool>>> _plans;

    public RowAuthorization(Guid actor, Guid? tenant, string operation,
        Dictionary<(string Resource, string Action, string Purpose), Expression<Func<Guid, Guid, bool>>> plans)
    {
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
}
