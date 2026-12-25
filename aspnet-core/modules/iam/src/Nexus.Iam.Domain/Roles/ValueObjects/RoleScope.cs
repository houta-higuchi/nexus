using Nexus.Iam.Authorization;

namespace Nexus.Iam.Roles;

public sealed class RoleScope
{
    private readonly Dictionary<string, string>? _settings;
    private readonly string _feature;
    private readonly Guid? _roleId;
    private readonly string? _roleName;
    private readonly long? _roleVersion;
    private readonly string? _origin;
    private readonly Guid? _organization;
    private readonly string _resource;
    private readonly string _operation;
    private readonly string _purpose;

    private readonly Guid[]? _allowedOrganizations;

    public RoleScope(string feature, Guid? organization, string resource, string operation, string purpose,
        Guid[]? allowedOrganizations = null, RoleFeatures? settings = null, string? origin = null)
    {
        _allowedOrganizations = allowedOrganizations?.ToArray();
        _roleId = settings?.RoleId;
        _roleName = settings?.RoleName;
        _roleVersion = settings?.Version;
        _origin = origin;
        _settings = settings?.ReadScopes();
        _feature = feature;
        _organization = organization;
        _resource = resource;
        _operation = operation;
        _purpose = purpose;
    }

    public string Feature { get { return _feature; } }
    public string? Origin { get { return _origin; } }
    public Guid? RoleId { get { return _roleId; } }
    public string? RoleName { get { return _roleName; } }
    public long? RoleVersion { get { return _roleVersion; } }
    public Guid? Organization { get { return _organization; } }

    public static string[] PolicyNames(IEnumerable<RoleScope> sources, string application) =>
        sources.Where(s => s._settings != null && s._feature.StartsWith(application + ":", StringComparison.Ordinal))
            .SelectMany(s => s._settings!.Values)
            .Where(scope => scope.StartsWith("policy:", StringComparison.Ordinal))
            .Select(scope => scope["policy:".Length..]).Distinct(StringComparer.Ordinal).ToArray();

    public string? Range(string feature, string key) =>
        feature == _feature ? _settings?.GetValueOrDefault(key) : null;

    // This view reports feature boundaries only. It grants no row or field access.
    public static Dictionary<string, Guid?[]> Features(IEnumerable<RoleScope> sources, Guid? selected)
    {
        var permissions = new Dictionary<string, Guid?[]>(StringComparer.Ordinal);
        foreach (var group in sources.GroupBy(s => s._feature))
        {
            var boundary = Resolve(group, group.Key, "", "", "", selected);
            if (boundary.Length > 0) permissions.Add(group.Key, boundary);
        }

        foreach (var feature in permissions.Keys.ToArray())
        {
            // Published features use an application namespace distinct from built-in permission names.
            var separator = feature.IndexOf(':');
            if (separator > 0)
            {
                var access = feature[..separator] + ApplicationGrants.AccessSuffix;
                if (!permissions.TryGetValue(access, out var admitted)) permissions.Remove(feature);
                else if (!admitted.Contains(null))
                {
                    var boundary = permissions[feature];
                    var effective = boundary.Contains(null) ? admitted : boundary.Intersect(admitted).ToArray();
                    if (effective.Length == 0) permissions.Remove(feature);
                    else permissions[feature] = effective;
                }
                continue;
            }
            if (feature.EndsWith(ApplicationGrants.AccessSuffix, StringComparison.Ordinal)) continue;
            if (!ApplicationGrants.Features.Contains(feature) ||
                !permissions.ContainsKey(feature.Split('.')[0] + ApplicationGrants.AccessSuffix))
                permissions.Remove(feature);
        }
        return permissions;
    }

    // Null is an explicit global boundary. Empty means no grant.
    public static Guid?[] Resolve(IEnumerable<RoleScope> sources,
        string feature, string resource, string operation, string purpose, Guid? selected = null)
    {
        var scopes = sources.Where(s => s._feature == feature && s._resource == resource &&
            s._operation == operation && s._purpose == purpose);
        var organizations = new HashSet<Guid?>();
        foreach (var scope in scopes)
        {
            // The policy operator must hold a direct global grant, including in the scope summary.
            if (feature == ApplicationGrants.MandatoryPolicies &&
                (scope._organization.HasValue || scope._allowedOrganizations != null))
                continue;
            if (selected.HasValue && scope._organization.HasValue && selected != scope._organization)
                continue;
            var boundary = selected ?? scope._organization;
            if (boundary.HasValue)
            {
                if (scope._allowedOrganizations == null || scope._allowedOrganizations.Contains(boundary.Value))
                    organizations.Add(boundary);
            }
            else if (scope._allowedOrganizations == null)
                return [null];
            else
                foreach (var id in scope._allowedOrganizations) organizations.Add(id);
        }
        return organizations.ToArray();
    }
}
