namespace Nexus.Application.Authorization;

public sealed class FieldPlan
{
    public static readonly FieldPlan Empty = new FieldPlan((_, _, _, _) => default, (_, _, _, _) => false, (_, _, _) => false);

    private readonly Func<Guid, Guid, (Guid Id, bool Member), string, FieldRead> read;

    private readonly Func<Guid, Guid, (Guid Id, bool Member), string, bool> export;
    private readonly Func<Guid, Guid, string, bool> write;

    public FieldPlan(Func<Guid, Guid, bool> matches, Dictionary<string, FieldRead> fields,
        IEnumerable<string>? writable = null, IEnumerable<string>? exportable = null)
        : this((org, owner, _, _) => matches(org, owner), fields, writable, exportable)
    {
    }

    public FieldPlan(Func<Guid, Guid, Guid, bool, bool> matches, Dictionary<string, FieldRead> fields,
        IEnumerable<string>? writable = null, IEnumerable<string>? exportable = null)
    {
        var snapshot = new Dictionary<string, FieldRead>(fields);
        var writes = writable?.ToHashSet(StringComparer.Ordinal) ?? [];
        var exports = exportable?.ToHashSet(StringComparer.Ordinal) ?? [];
        export = (org, owner, project, field) => exports.Contains(field) && matches(org, owner, project.Id, project.Member);
        write = (org, owner, field) => writes.Contains(field) && matches(org, owner, Guid.Empty, false);
        read = (org, owner, project, field) => matches(org, owner, project.Id, project.Member) ? snapshot.GetValueOrDefault(field) : default;
    }

    private FieldPlan(Func<Guid, Guid, (Guid Id, bool Member), string, FieldRead> read,
        Func<Guid, Guid, (Guid Id, bool Member), string, bool> export, Func<Guid, Guid, string, bool> write)
    {
        this.read = read;
        this.export = export;
        this.write = write;
    }

    public FieldPlan Union(FieldPlan other) => new FieldPlan((org, owner, project, field) =>
        read(org, owner, project, field).Union(other.read(org, owner, project, field)),
        (org, owner, project, field) => export(org, owner, project, field) || other.export(org, owner, project, field),
        (org, owner, field) => write(org, owner, field) || other.write(org, owner, field));

    public FieldPlan Intersect(FieldPlan other) => new FieldPlan((org, owner, project, field) =>
        read(org, owner, project, field).Intersect(other.read(org, owner, project, field)),
        (org, owner, project, field) => export(org, owner, project, field) && other.export(org, owner, project, field),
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

    public Dictionary<string, object?> Export(Guid organization, Guid owner, Dictionary<string, object?> values,
        (Guid Id, bool Member) project = default, IReadOnlyDictionary<string, string[]>? derived = null)
    {
        var result = new Dictionary<string, object?>();
        foreach (var (field, value) in values)
        {
            if (!export(organization, owner, project, field)) continue;
            // The trusted projection must list all original inputs. Reject chained or missing sources.
            if (derived != null && derived.TryGetValue(field, out var sources) &&
                (sources is not { Length: > 0 } || sources.Any(source => derived.ContainsKey(source) ||
                    !export(organization, owner, project, source) || !read(organization, owner, project, source).IsPlain)))
                continue;
            if (read(organization, owner, project, field).TryRead(value, out var output)) result.Add(field, output);
        }
        return result;
    }
}
