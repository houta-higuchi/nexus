using System.Globalization;
using System.Linq.Expressions;
using System.Text.Json;
using Nexus.Iam.Errors;
using Volo.Abp;

namespace Nexus.Iam.Roles;

public sealed class RowCondition
{
    private delegate Expression Predicate(RowContext context, Guid? assignment, ParameterExpression org, ParameterExpression owner);
    private readonly Predicate predicate;

    public RowCondition(JsonElement rule)
    {
        var remaining = 64;
        predicate = Read(rule, 1, ref remaining);
    }

    public Expression<Func<Guid, Guid, bool>> Bind(RowContext context, Guid? assignment)
    {
        var org = Expression.Parameter(typeof(Guid), "organization");
        var owner = Expression.Parameter(typeof(Guid), "owner");
        var result = predicate(context, assignment, org, owner);
        if (assignment.HasValue)
            result = Expression.AndAlso(In(context.Subtree(assignment), org), result);
        return Expression.Lambda<Func<Guid, Guid, bool>>(result, org, owner);
    }

    private static Expression In(Guid[] values, ParameterExpression org)
    {
        Expression<Func<Guid, bool>> matches = id => Enumerable.Contains(values, id);
        return Expression.Invoke(matches, org);
    }

    private static Predicate Read(JsonElement rule, int depth, ref int remaining)
    {
        if (depth > 6 || --remaining < 0 || rule.ValueKind != JsonValueKind.Object) throw Invalid();
        string Text(string key) => rule.TryGetProperty(key, out var item) && item.ValueKind == JsonValueKind.String
            ? item.GetString()! : throw Invalid();
        var type = Text("type");
        if (type is "and" or "or")
        {
            if (rule.EnumerateObject().Count() != 2 || !rule.TryGetProperty("children", out var children)
                || children.ValueKind != JsonValueKind.Array || children.GetArrayLength() == 0) throw Invalid();
            var predicates = new List<Predicate>();
            foreach (var child in children.EnumerateArray()) predicates.Add(Read(child, depth + 1, ref remaining));
            return (context, assignment, org, owner) => predicates.Select(p => p(context, assignment, org, owner))
                .Aggregate((a, b) => type == "and" ? Expression.AndAlso(a, b) : Expression.OrElse(a, b));
        }
        if (depth == 1 || type != "comparison" || rule.EnumerateObject().Count() != 4) throw Invalid();
        var field = Text("field");
        var op = Text("operator");
        if (field == "businessDate")
        {
            if (!DateOnly.TryParseExact(Text("value"), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var date) || op is not ("eq" or "le" or "ge")) throw Invalid();
            return (context, _, _, _) => Expression.Constant(op switch
            {
                "le" => context.BusinessDate <= date,
                "ge" => context.BusinessDate >= date,
                _ => context.BusinessDate == date
            });
        }
        var binding = Text("binding");
        if (field == "owner" && op == "eq" && binding == "currentUser")
            return (context, _, _, owner) => Expression.Equal(owner, Expression.Constant(context.Actor));
        if (field != "organization" || op is not ("eq" or "in") ||
            binding is not ("primary" or "assignment" or "factory")) throw Invalid();
        return (context, assignment, org, _) =>
        {
            var id = binding switch
            {
                "primary" => context.Primary,
                "factory" => context.Factory(assignment),
                _ => assignment
            };
            if (!id.HasValue) return Expression.Constant(false);
            return op == "in" ? In(context.Subtree(id), org) : Expression.Equal(org, Expression.Constant(id.Value));
        };
    }

    private static BusinessException Invalid() => new BusinessException(IamErrorCodes.InvalidRequest);
}
