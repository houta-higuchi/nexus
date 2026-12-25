using System.Globalization;
using System.Linq.Expressions;
using System.Text.Json;
using Nexus.Iam.Errors;
using Volo.Abp;

namespace Nexus.Iam.Roles;

public sealed class RowCondition
{
    private delegate Expression Predicate(RowContext context, Guid? assignment, ParameterExpression org,
        ParameterExpression owner, ParameterExpression project, ParameterExpression member);
    private readonly HashSet<(string Field, Guid Code)> references = new HashSet<(string, Guid)>();
    public IEnumerable<(string Field, Guid Code)> References { get { return references; } }
    public bool RequiresProject { get { return RequiresMembership || references.Any(r => r.Field == "projectId"); } }
    private bool requiresMembership;
    public bool RequiresMembership { get { return requiresMembership; } }
    private readonly Predicate predicate;
    private readonly JsonElement definition;

    public RowCondition(JsonElement rule)
    {
        var remaining = 64;
        predicate = Read(rule, 1, ref remaining);
        definition = rule.Clone();
    }

    // Only the validated currentUser comparison and projectMember have the same shape on the wire.
    public (JsonElement Condition, JsonElement Bindings) BindProtocol(RowContext context, Guid assignment)
    {
        var bindings = new Dictionary<string, object>
        {
            ["assignment"] = new { type = "id", values = context.Subtree(assignment) }
        };
        Validate(definition);
        var boundary = new { type = "comparison", field = "organizationId", @operator = "in", binding = "assignment" };
        var condition = new { type = "and", children = new object[] { boundary, definition } };
        return (JsonSerializer.SerializeToElement(condition), JsonSerializer.SerializeToElement(bindings));

        void Validate(JsonElement node)
        {
            switch (node.GetProperty("type").GetString())
            {
                case "and" or "or":
                    foreach (var child in node.GetProperty("children").EnumerateArray()) Validate(child);
                    break;
                case "relation" when node.GetProperty("name").GetString() == "projectMember":
                    break;
                case "comparison" when node.GetProperty("field").GetString() == "owner" &&
                    node.GetProperty("operator").GetString() == "eq" && node.GetProperty("binding").GetString() == "currentUser":
                    bindings["currentUser"] = new { type = "id", values = new[] { context.Actor } };
                    break;
                default: throw Invalid();
            }
        }
    }

    public Expression<Func<Guid, Guid, bool>> Bind(RowContext context, Guid? assignment)
    {
        if (RequiresProject) throw Invalid();
        var plan = BindProject(context, assignment);
        return Expression.Lambda<Func<Guid, Guid, bool>>(plan.Body, plan.Parameters.Take(2));
    }

    public Expression<Func<Guid, Guid, Guid, bool, bool>> BindProject(RowContext context, Guid? assignment)
    {
        var project = Expression.Parameter(typeof(Guid), "project");
        var member = Expression.Parameter(typeof(bool), "member");
        var org = Expression.Parameter(typeof(Guid), "organization");
        var owner = Expression.Parameter(typeof(Guid), "owner");
        var result = predicate(context, assignment, org, owner, project, member);
        if (assignment.HasValue)
            result = Expression.AndAlso(In(context.Subtree(assignment), org), result);
        return Expression.Lambda<Func<Guid, Guid, Guid, bool, bool>>(result, org, owner, project, member);
    }

    private static Expression In(Guid[] values, ParameterExpression org)
    {
        Expression<Func<Guid, bool>> matches = id => Enumerable.Contains(values, id);
        return Expression.Invoke(matches, org);
    }

    private Predicate Read(JsonElement rule, int depth, ref int remaining)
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
            return (context, assignment, org, owner, project, member) => predicates.Select(p => p(context, assignment, org, owner, project, member))
                .Aggregate((a, b) => type == "and" ? Expression.AndAlso(a, b) : Expression.OrElse(a, b));
        }
        if (depth == 1) throw Invalid();
        if (type == "relation" && rule.EnumerateObject().Count() == 2 && Text("name") == "projectMember")
        {
            requiresMembership = true;
            return (_, _, _, _, project, member) => Expression.AndAlso(
                Expression.NotEqual(project, Expression.Constant(Guid.Empty)), member);
        }
        if (type != "comparison" || rule.EnumerateObject().Count() != 4) throw Invalid();
        var field = Text("field");
        var op = Text("operator");
        if (field is "organizationId" or "projectId")
        {
            if (op != "eq" || !Guid.TryParseExact(Text("value"), "D", out var code) || code == Guid.Empty)
                throw Invalid();
            references.Add((field, code));
            return (_, _, org, _, project, _) =>
                Expression.Equal(field == "organizationId" ? org : project, Expression.Constant(code));
        }
        if (field == "businessDate")
        {
            if (!DateOnly.TryParseExact(Text("value"), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var date) || op is not ("eq" or "le" or "ge")) throw Invalid();
            return (context, _, _, _, _, _) => Expression.Constant(op switch
            {
                "le" => context.BusinessDate <= date,
                "ge" => context.BusinessDate >= date,
                _ => context.BusinessDate == date
            });
        }
        var binding = Text("binding");
        if (field == "owner" && op == "eq" && binding == "currentUser")
            return (context, _, _, owner, _, _) => Expression.Equal(owner, Expression.Constant(context.Actor));
        if (field != "organization" || op is not ("eq" or "in") ||
            binding is not ("primary" or "assignment" or "factory")) throw Invalid();
        return (context, assignment, org, _, _, _) =>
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
