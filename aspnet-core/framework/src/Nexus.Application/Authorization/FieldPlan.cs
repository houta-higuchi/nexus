namespace Nexus.Application.Authorization;

public sealed class FieldPlan
{
    public static readonly FieldPlan Empty = new FieldPlan((_, _, _) => default);

    private readonly Func<Guid, Guid, string, FieldRead> read;

    public FieldPlan(Func<Guid, Guid, bool> matches, Dictionary<string, FieldRead> fields)
    {
        var snapshot = new Dictionary<string, FieldRead>(fields);
        read = (org, owner, field) => matches(org, owner) ? snapshot.GetValueOrDefault(field) : default;
    }

    private FieldPlan(Func<Guid, Guid, string, FieldRead> read)
    {
        this.read = read;
    }

    public FieldPlan Union(FieldPlan other) => new FieldPlan((org, owner, field) =>
        read(org, owner, field).Union(other.read(org, owner, field)));

    public FieldPlan Intersect(FieldPlan other) => new FieldPlan((org, owner, field) =>
        read(org, owner, field).Intersect(other.read(org, owner, field)));

    public Dictionary<string, object?> Project(Guid organization, Guid owner, Dictionary<string, object?> values)
    {
        var result = new Dictionary<string, object?>();
        foreach (var (field, value) in values)
            if (read(organization, owner, field).TryRead(value, out var output)) result.Add(field, output);
        return result;
    }
}
