using System.Text.Json;
using System.Text.Json.Nodes;
using Nexus.Iam.Manifests;
using Nexus.Iam.Users;
using Nexus.Iam.Roles;
using Volo.Abp.Domain.Services;
using Volo.Abp.Identity;

namespace Nexus.Iam.Authorization;

public sealed class IamMigration : DomainService
{
    public const string RollbackVersion = "1.0.1";
    public const string Profiles = "IamProfiles";
    public const string Management = "IamManagement";
    private static readonly HashSet<string> ManagementApis = ReadManagementApis();
    private readonly AdministratorGuard guard;
    private readonly IUserDirectoryRepository directory;
    private readonly GrantComparison comparison;
    private readonly IManifestRepository manifests;
    private readonly IdentitySecurityLogManager audit;
    private readonly TimeProvider clock;
    private readonly IScopedRoleRepository scoped;
    private readonly IIdentityUserRepository users;

    public IamMigration(AdministratorGuard guard, IUserDirectoryRepository directory, GrantComparison comparison,
        IManifestRepository manifests, IdentitySecurityLogManager audit, TimeProvider clock,
        IScopedRoleRepository scoped, IIdentityUserRepository users)
    {
        this.guard = guard;
        this.directory = directory;
        this.comparison = comparison;
        this.manifests = manifests;
        this.audit = audit;
        this.clock = clock;
        this.scoped = scoped;
        this.users = users;
    }

    private static HashSet<string> ReadManagementApis()
    {
        using var stream = typeof(IamMigration).Assembly.GetManifestResourceStream(Management + ".json")!;
        using var manifest = JsonDocument.Parse(stream);
        return manifest.RootElement.GetProperty("apis").EnumerateArray()
            .Select(api => api.GetProperty("code").GetString()!).ToHashSet(StringComparer.Ordinal);
    }

    public static bool Manages(string code) => ManagementApis.Contains(code);

    // The role assignment pilot can be published before switching the management batch.
    public static bool Reserved(string code) => Manages(code) && code != "IAM.User.AssignRoles";

    public static HashSet<string> ProfileFeatures(List<RoleScope> sources) =>
        RoleScope.Features(sources, null).Keys.Where(k => k.StartsWith("IAM:", StringComparison.Ordinal))
            .Select(k => k[4..]).ToHashSet(StringComparer.Ordinal);

    public static bool Owns(string module) => module is Management or Profiles;

    public static bool IsCandidate(PermissionManifest manifest) =>
        Owns(manifest.Module) && manifest.ModuleVersion == "1.0.0";

    public static bool IsActive(PermissionManifest manifest) =>
        Owns(manifest.Module) && !IsCandidate(manifest);

    public async Task RunAsync(string step, string module, string baseline, GrantReview[] reviews, CancellationToken ct)
    {
        if (!Owns(module)) throw new ArgumentException("Unknown IAM migration batch.");
        await guard.LockAsync(ct);
        if (!await manifests.LockApplicationAsync("IAM", ct)) throw new InvalidOperationException("IAM is unavailable.");
        var active = await manifests.CurrentAsync("IAM", ct);
        if (PermissionManifest.CatalogRevision(active) != baseline)
            throw new InvalidOperationException("Stale IAM catalog revision.");
        var current = active.SingleOrDefault(m => m.Module == module);
        await using var stream = typeof(IamMigration).Assembly.GetManifestResourceStream(module + ".json")!;
        var content = (await JsonNode.ParseAsync(stream, cancellationToken: ct))!;
        content["baseRevision"] = baseline;
        if (module == Profiles)
        {
            // Detail is a new contract. Listing a directory must not automatically open it.
            content["features"]!.AsArray().Add(JsonSerializer.SerializeToNode(new { code = "User.Detail", name = "查看用户详情" }));
            content["apis"]!.AsArray().Single(a => (string?)a!["code"] == "IAM.User.Get")!["requiredFeatures"] = "User.Detail";
        }
        var rollback = step == "rollback";
        if (current != null && (step == "switch" && IsCandidate(current) ||
            rollback && current.ModuleVersion == "2.0.0"))
        {
            // Replay the exact same contract. Never restore old role data or historical overrides.
            var original = await manifests.PublishedAsync("IAM", module, "1.0.0", ct)
                ?? throw new InvalidOperationException("Missing IAM migration baseline.");
            var previous = JsonNode.Parse(original.Content)!;
            previous["baseRevision"] = baseline;
            if (!JsonNode.DeepEquals(previous, content))
                throw new InvalidOperationException("Incompatible IAM migration contract.");
            var closed = await VerifyAsync(current, reviews, rollback, ct);
            foreach (var api in previous["apis"]!.AsArray())
                if (closed.Contains((string)api!["operation"]!)) api["enabled"] = false;
            content = previous;
            content["moduleVersion"] = rollback ? RollbackVersion : "2.0.0";
        }
        else if (step != "stage" || current != null)
            throw new InvalidOperationException("Invalid IAM migration transition.");
        var next = await PermissionManifest.PublishAsync("IAM", module, JsonSerializer.SerializeToElement(content),
            active, manifests, ct);
        await manifests.AddAsync(next);
        await audit.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = "Nexus.DbMigrator", Action = "IamMigration", ClientId = "IAM",
            UserName = Environment.UserName, ExtraProperties =
            {
                ["TargetId"] = module, ["Before"] = baseline, ["After"] = $"{step} r{next.Revision}"
            }
        });
    }

    private async Task<HashSet<string>> VerifyAsync(PermissionManifest manifest, GrantReview[] reviews,
        bool rollback, CancellationToken ct)
    {
        var administrator = false;
        var profiles = manifest.Module == Profiles;
        var contributions = RoleFeatures.Contributions([manifest]);
        var owners = profiles ? (await scoped.HierarchyAsync(ct)).Where(o => o.Enabled).Select(o => o.Id).ToHashSet() : [];
        var differences = new Dictionary<string, GrantDifference>(StringComparer.Ordinal);
        for (var page = 1; ; page++)
        {
            var (total, entries) = await directory.ListAsync(null, page, 100, ct);
            foreach (var user in entries)
            {
                if (profiles && !owners.Contains(user.PrimaryId))
                {
                    if (!rollback) throw new InvalidOperationException("Missing user ownership.");
                    return ["IAM.User.List", "IAM.User.Get", "IAM.User.Update"];
                }
                var report = await comparison.ReplayAsync(user.Id, "IAM", manifest.Module, manifest.Revision, ct, reviews);
                var eligible = user.IsActive && user.Roles.Contains(AdministratorGuard.Role) &&
                    (!user.LockoutEnabled || user.LockoutEnd == null || user.LockoutEnd <= clock.GetUtcNow()) &&
                    !string.IsNullOrEmpty((await users.GetAsync(user.Id, includeDetails: false, cancellationToken: ct)).PasswordHash);
                var sources = profiles ? await scoped.SourcesAsync(user.Id, ct) : [];
                foreach (var row in report.Rows.Where(r => r.Api != null))
                {
                    if (row.Required.Count == 0)
                    {
                        if (row.Difference != GrantDifference.Equivalent || row.Candidate != false)
                            differences[row.Operation] = row.Difference;
                        continue;
                    }
                    var scope = reviews.SingleOrDefault(r =>
                        r.Match(user.Id, "IAM", manifest.Module, manifest.Revision, row.Operation) != null);
                    var matches = report.CanSwitch(user.Id, "IAM", manifest.Module, manifest.Revision,
                        row.Operation, row.Operation, scope);
                    if (row.ScopePending)
                    {
                        foreach (var (key, feature) in contributions.Where(c => c.Key.Split('/')[1] == row.Operation))
                            matches &= sources.Any(s => s.Range("IAM:" + feature, key) is { } range &&
                                (s.Organization != null || range is not ("organization" or "subtree")));
                    }
                    if (!matches) differences[row.Operation] = row.Difference;
                    eligible &= (matches || rollback) && (row.ScopePending || row.Candidate == true);
                }
                administrator |= eligible;
            }
            if (page * 100 >= total) break;
        }
        if (!administrator || !rollback && differences.Count > 0)
            throw new InvalidOperationException($"IAM switch blocked. Valid administrator: {administrator}. {string.Join(", ", differences)}");
        return differences.Keys.ToHashSet(StringComparer.Ordinal);
    }
}
