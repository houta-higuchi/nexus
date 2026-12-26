using System.Linq.Expressions;
using Volo.Abp.Authorization;

namespace Nexus.Application.Authorization;

// Only trusted module registrations supply expressions. Policy data never selects a CLR type.
public sealed class MandatoryExecutor
{
    private readonly string _application;
    private readonly string _module;
    private readonly string _resource;
    private readonly string _name;
    private readonly HashSet<string> _actions;
    private readonly Expression<Func<Guid, int, bool>> _additional;

    public MandatoryExecutor(string application, string module, string resource, string name,
        IEnumerable<string> actions, Expression<Func<Guid, int, bool>> additional)
    {
        _application = application;
        _module = module;
        _resource = resource;
        _name = name;
        _actions = actions.ToHashSet(StringComparer.Ordinal);
        _additional = additional;
    }

    public string Name { get { return _name; } }

    public bool Matches(string application, string module, string resource) =>
        application == _application && module == _module && resource == _resource;

    public bool Supports(IEnumerable<string> actions) => _actions.IsSupersetOf(actions);

    public Expression<Func<Guid, int, bool>> Bind(Guid? companyId, int? maximumLevel, IEnumerable<string> actions)
    {
        if (!companyId.HasValue || companyId == Guid.Empty || maximumLevel is null or < 0 || !Supports(actions))
            throw new AbpAuthorizationException();
        var company = _additional.Parameters[0];
        var level = _additional.Parameters[1];
        var condition = Expression.AndAlso(Expression.Equal(company, Expression.Constant(companyId.Value)),
            Expression.LessThanOrEqual(level, Expression.Constant(maximumLevel.Value)));
        return Expression.Lambda<Func<Guid, int, bool>>(Expression.AndAlso(condition, _additional.Body), company, level);
    }
}
