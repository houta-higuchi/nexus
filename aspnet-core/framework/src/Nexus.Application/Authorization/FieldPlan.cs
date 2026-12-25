namespace Nexus.Application.Authorization;

public sealed class FieldPlan
{
    public static readonly FieldPlan Empty = new FieldPlan((_, _, _, _) => default, (_, _, _) => false);

    private readonly Func<Guid, Guid, (Guid Id, bool Member), string, FieldRead> read;

    private readonly Func<Guid, Guid, string, bool> write;

    public FieldPlan(Func<Guid, Guid, bool> matches, Dictionary<string, FieldRead> fields,
        IEnumerable<string>? writable = null) : this((org, owner, _, _) => matches(org, owner), fields, writable)
    {
    }

    public FieldPlan(Func<Guid, Guid, Guid, bool, bool> matches, Dictionary<string, FieldRead> fields,
        IEnumerable<string>? writable = null)
    {
        var snapshot = new Dictionary<string, FieldRead>(fields);
        var writes = writable?.ToHashSet(StringComparer.Ordinal) ?? [];
        write = (org, owner, field) => writes.Contains(field) && matches(org, owner, Guid.Empty, false);
        read = (org, owner, project, field) => matches(org, owner, project.Id, project.Member) ? snapshot.GetValueOrDefault(field) : default;
    }

    private FieldPlan(Func<Guid, Guid, (Guid Id, bool Member), string, FieldRead> read, Func<Guid, Guid, string, bool> write)
    {
        this.read = read;
        this.write = write;
    }

    public FieldPlan Union(FieldPlan other) => new FieldPlan((org, owner, project, field) =>
        read(org, owner, project, field).Union(other.read(org, owner, project, field)),
        (org, owner, field) => write(org, owner, field) || other.write(org, owner, field));

    public FieldPlan Intersect(FieldPlan other) => new FieldPlan((org, owner, project, field) =>
        read(org, owner, project, field).Intersect(other.read(org, owner, project, field)),
        (org, owner, field) => write(org, owner, field) && other.write(org, owner, field));

    public bool CanWrite(Guid organization, Guid owner, string field) => write(organization, owner, field);

    public bool IsMasked(Guid organization, Guid owner, string field, (Guid Id, bool Member) project = default) =>
        read(organization, owner, project, field).IsMasked;

    public Dictionary<string, object?> Project(Guid organization, Guid owner, Dictionary<string, object?> values,
        (Guid Id, bool Member) project = default)
    {
        var result = new Dictionary<string, object?>();
        foreach (var (field, value) in values)
            if (read(organization, owner, project, field).TryRead(value, out var output)) result.Add(field, output);
        return result;
    }
}
