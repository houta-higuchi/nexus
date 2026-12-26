using Volo.Abp.Authorization;

namespace Nexus.Application.Authorization;

public sealed class FieldPlan
{
    public static readonly FieldPlan Empty = new FieldPlan((_, _, _, _) => default, (_, _, _, _) => false,
        (_, _, _) => false, (_, _, _, _, _) => false);

    private readonly Func<Guid, Guid, (Guid Id, bool Member), string, FieldRead> read;

    private readonly Func<Guid, Guid, (Guid Id, bool Member), string, bool> export;
    private readonly Func<Guid, Guid, string, bool> write;
    private readonly Func<Guid, Guid, (Guid Id, bool Member), string, string, bool> query;

    public FieldPlan(Func<Guid, Guid, bool> matches, Dictionary<string, FieldRead> fields,
        IEnumerable<string>? writable = null, IEnumerable<string>? exportable = null,
        IEnumerable<(string Field, string Permission)>? queries = null)
        : this((org, owner, _, _) => matches(org, owner), fields, writable, exportable, queries)
    {
    }

    public FieldPlan(Func<Guid, Guid, Guid, bool, bool> matches, Dictionary<string, FieldRead> fields,
        IEnumerable<string>? writable = null, IEnumerable<string>? exportable = null,
        IEnumerable<(string Field, string Permission)>? queries = null)
    {
        var snapshot = new Dictionary<string, FieldRead>(fields);
        var writes = writable?.ToHashSet(StringComparer.Ordinal) ?? [];
        var exports = exportable?.ToHashSet(StringComparer.Ordinal) ?? [];
        var permissions = queries?.ToHashSet() ?? [];
        query = (org, owner, project, field, permission) => permissions.Contains((field, permission))
            && matches(org, owner, project.Id, project.Member);
        export = (org, owner, project, field) => exports.Contains(field) && matches(org, owner, project.Id, project.Member);
        write = (org, owner, field) => writes.Contains(field) && matches(org, owner, Guid.Empty, false);
        read = (org, owner, project, field) => matches(org, owner, project.Id, project.Member) ? snapshot.GetValueOrDefault(field) : default;
    }

    private FieldPlan(Func<Guid, Guid, (Guid Id, bool Member), string, FieldRead> read,
        Func<Guid, Guid, (Guid Id, bool Member), string, bool> export, Func<Guid, Guid, string, bool> write,
        Func<Guid, Guid, (Guid Id, bool Member), string, string, bool> query)
    {
        this.read = read;
        this.export = export;
        this.write = write;
        this.query = query;
    }

    public FieldPlan Union(FieldPlan other) => new FieldPlan((org, owner, project, field) =>
        read(org, owner, project, field).Union(other.read(org, owner, project, field)),
        (org, owner, project, field) => export(org, owner, project, field) || other.export(org, owner, project, field),
        (org, owner, field) => write(org, owner, field) || other.write(org, owner, field),
        (org, owner, project, field, permission) => query(org, owner, project, field, permission)
            || other.query(org, owner, project, field, permission));

    public FieldPlan Intersect(FieldPlan other) => new FieldPlan((org, owner, project, field) =>
        read(org, owner, project, field).Intersect(other.read(org, owner, project, field)),
        (org, owner, project, field) => export(org, owner, project, field) && other.export(org, owner, project, field),
        (org, owner, field) => write(org, owner, field) && other.write(org, owner, field),
        (org, owner, project, field, permission) => query(org, owner, project, field, permission)
            && other.query(org, owner, project, field, permission));

    public bool CanQuery(Guid organization, Guid owner, string field, string permission,
        (Guid Id, bool Member) project = default, IReadOnlyDictionary<string, string[]>? derived = null)
    {
        bool Allowed(string code) => read(organization, owner, project, code).IsPlain &&
            query(organization, owner, project, code, permission == "group" ? "aggregate" : permission);
        return permission is "filter" or "sort" or "aggregate" or "group" &&
            Allowed(field) && SourcesAllowed(field, derived, Allowed);
    }

    // Trusted mappings must list original inputs. Reject missing, chained and circular dependencies.
    private static bool SourcesAllowed(string field, IReadOnlyDictionary<string, string[]>? derived,
        Func<string, bool> allowed) =>
        derived == null || !derived.TryGetValue(field, out var sources) ||
        sources is { Length: > 0 } && sources.All(source => !string.IsNullOrWhiteSpace(source) &&
            !derived.ContainsKey(source) && allowed(source));

    public bool CanWrite(Guid organization, Guid owner, string field) => write(organization, owner, field);

    public bool IsMasked(Guid organization, Guid owner, string field, (Guid Id, bool Member) project = default) =>
        read(organization, owner, project, field).IsMasked;

    public Dictionary<string, object?> Project(Guid organization, Guid owner, Dictionary<string, object?> values,
        (Guid Id, bool Member) project = default, IReadOnlyDictionary<string, string[]>? derived = null) =>
        Output(organization, owner, values, project, derived, false);

    public Dictionary<string, object?> Export(Guid organization, Guid owner, Dictionary<string, object?> values,
        (Guid Id, bool Member) project = default, IReadOnlyDictionary<string, string[]>? derived = null,
        IDictionary<string, string?>? exportMasks = null) =>
        Output(organization, owner, values, project, derived, true, exportMasks);

    private Dictionary<string, object?> Output(Guid organization, Guid owner, Dictionary<string, object?> values,
        (Guid Id, bool Member) project, IReadOnlyDictionary<string, string[]>? derived, bool download,
        IDictionary<string, string?>? exportMasks = null)
    {
        bool Allowed(string field) => !download || export(organization, owner, project, field);
        var result = new Dictionary<string, object?>();
        foreach (var (field, value) in values)
        {
            // Never let an object or collection bypass the field map through a plain scalar.
            if (value is not (null or string or Guid or decimal or int or long or bool or DateOnly or DateTimeOffset))
                throw new AbpAuthorizationException();
            if (!Allowed(field) || !SourcesAllowed(field, derived,
                    source => Allowed(source) && read(organization, owner, project, source).IsPlain)) continue;
            var permission = read(organization, owner, project, field);
            if (!permission.TryRead(value, out var output)) continue;
            result.Add(field, output);
            exportMasks?.Add(field, permission.Describe().Mask);
        }
        return result;
    }
}
