using System.Data;
using System.Text.Json;
using Nexus.Iam.Manifests;
using Nexus.Iam.Roles;
using Volo.Abp.Domain.Services;
using Volo.Abp.Identity;
using Volo.Abp.Uow;

namespace Nexus.Iam.Authorization;

public sealed class GrantComparison : DomainService
{
    private readonly IUnitOfWorkManager _units;
    private readonly IIdentityUserRepository _users;
    private readonly ApplicationAccess _access;
    private readonly IRoleRepository _roles;
    private readonly IScopedRoleRepository _scoped;
    private readonly IManifestRepository _manifests;

    public GrantComparison(IUnitOfWorkManager units, IIdentityUserRepository users, ApplicationAccess access,
        IRoleRepository roles, IManifestRepository manifests, IScopedRoleRepository scoped)
    {
        _units = units;
        _users = users;
        _access = access;
        _roles = roles;
        _scoped = scoped;
        _manifests = manifests;
    }

    public async Task<GrantReport> CompareAsync(Guid userId, string application, string module, long revision,
        CancellationToken ct, GrantReview? review = null)
    {
        using var unit = _units.Begin(new AbpUnitOfWorkOptions
        {
            IsTransactional = true, IsolationLevel = IsolationLevel.RepeatableRead
        }, requiresNew: true);
        var report = await ReplayAsync(userId, application, module, revision, ct, review == null ? [] : [review]);
        await unit.CompleteAsync(ct);
        return report;
    }

    internal async Task<GrantReport> ReplayAsync(Guid userId, string application, string module, long revision,
        CancellationToken ct, GrantReview[] reviews)
    {
        var baseline = LegacyOperations.For(application);
        var user = await _users.GetAsync(userId, includeDetails: true, cancellationToken: ct);
        var grants = await _access.PermissionsAsync(userId, application, ct);
        var manifest = (await _manifests.CurrentAsync(application, ct))
            .SingleOrDefault(m => m.Module == module && m.Revision == revision);
        var apis = manifest?.Effective().GetProperty("apis").EnumerateArray()
            .ToDictionary(api => api.GetProperty("operation").GetString()!) ?? [];
        var features = application == "IAM" && module == IamMigration.Profiles
            ? IamMigration.ProfileFeatures(await _scoped.SourcesAsync(userId, ct))
            : await _roles.DirectFeaturesAsync(userId, application, ct);
        var access = application + ApplicationGrants.AccessSuffix;
        var admitted = grants.Contains(access);
        var rows = new List<GrantComparisonRow>();
        baseline.Add(access, [access]);
        foreach (var operation in baseline.Keys.Union(apis.Keys))
        {
            var required = baseline.GetValueOrDefault(operation);
            var legacy = required != null && required.All(grants.Contains);
            if (!apis.TryGetValue(operation, out var api))
            {
                rows.Add(new GrantComparisonRow(operation, null, required!, legacy,
                    manifest != null && operation == access ? admitted : null, unavailable: manifest == null));
                continue;
            }

            var eligible = Eligible(api, operation, features, admitted, user.IsActive);
            // Missing legacy ownership cannot justify a global row grant, even for administrators.
            var scopePending = eligible && (api.GetProperty("uses").GetArrayLength() > 0 ||
                application == "File" && operation != access && operation != ApplicationGrants.FileWorkbench);
            rows.Add(new GrantComparisonRow(operation, api.GetProperty("code").GetString(), required ?? [],
                legacy, eligible, scopePending, reviews.Select(r => r.Match(userId, application, module, revision, operation))
                    .SingleOrDefault(reference => reference != null)));
        }
        return new GrantReport(userId, user.Roles.Select(r => r.RoleId).Order().ToArray(), application, module,
            revision, manifest?.ModuleVersion, rows);
    }

    private static bool Eligible(JsonElement api, string operation, HashSet<string> features, bool admitted, bool active)
    {
        if (!api.GetProperty("enabled").GetBoolean()) return false;
        var mode = api.GetProperty("mode").GetString();
        if (mode == "public") return true;
        if (!api.GetProperty("subjects").EnumerateArray().Any(s => s.GetString() == "user")) return false;
        return mode switch
        {
            "authenticated" => active,
            "application" => admitted,
            "feature" => admitted && FeatureRule.Allows(api, operation, features),
            _ => false
        };
    }
}
