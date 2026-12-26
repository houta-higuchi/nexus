using Nexus.Iam.Permissions;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text.Json;
using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Authorization;
using Nexus.Iam.Manifests;
using Nexus.Iam.Organizations;
using Nexus.Iam.Roles;

namespace Nexus.Iam.Explanations;

internal sealed class ExplanationTrace
{
    private readonly ExplanationRow row;
    private readonly string resource;
    private readonly AdminDelegation? boundary;
    private readonly List<ExplanationReasonDto> reasons = new List<ExplanationReasonDto>();
    private bool unavailable;
    public bool IsUnavailable { get { return unavailable; } }

    public void Unavailable() => unavailable = true;

    private string revision = "unavailable";

    public ExplanationTrace(ExplanationRow row, string resource, AdminDelegation? boundary)
    {
        this.row = row;
        this.resource = resource;
        this.boundary = boundary;
    }

    public void Admission(HashSet<string> grants)
    {
        reasons.Add(new ExplanationReasonDto("identity", "active"));
        reasons.Add(new ExplanationReasonDto("application", grants.Contains(IamPermissions.IamAccess) ? "admitted" : "denied"));
    }

    public void Capture(long catalog, JsonElement api, List<RoleScope> sources, RowContext context,
        List<Organization> hierarchy, List<RowPolicy> rules, Dictionary<string, RowCondition> policies,
        List<MandatoryPolicy> ceilings, Dictionary<string, Expression<Func<Guid, int, bool>>> limits, Guid? selected)
    {
        var snapshot = new
        {
            catalog, context.Actor, context.Primary,
            roles = sources.Where(s => s.Feature.StartsWith("IAM:", StringComparison.Ordinal) ||
                s.Feature.StartsWith("IAM.", StringComparison.Ordinal))
                .Select(s => new { s.RoleId, s.RoleVersion, s.Origin, s.Organization, s.Feature })
                .OrderBy(s => s.RoleId).ThenBy(s => s.Organization).ThenBy(s => s.Feature).ThenBy(s => s.Origin),
            organizations = hierarchy.OrderBy(o => o.Id).Select(o => new { o.Id, o.Version }),
            policies = rules.OrderBy(p => p.Id).Select(p => new { p.Id, p.Version }),
            mandatory = ceilings.OrderBy(p => p.Id).Select(p => new { p.Id, p.Version })
        };
        revision = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(snapshot)));
        if (selected.HasValue) reasons.Add(new ExplanationReasonDto("organization", "selected", organization: selected));
        if (limits.TryGetValue(resource, out var ceiling))
            reasons.Add(new ExplanationReasonDto("mandatory",
                ceiling.Compile(preferInterpretation: true)(row.Organization, row.Level) ? "satisfied" : "denied"));

        var available = RoleScope.Features(sources, selected);
        var operation = api.GetProperty("operation").GetString()!;
        var features = FeatureRule.Leaves(api.GetProperty("linkedFeatures"));
        if (api.TryGetProperty("requiredFeatures", out var required)) features = features.Concat(FeatureRule.Leaves(required));
        foreach (var feature in features.Distinct())
        {
            var key = "IAM:" + feature;
            if (!available.ContainsKey(key)) continue;
            reasons.Add(new ExplanationReasonDto("feature", "granted", feature: feature));
            foreach (var source in sources.Where(s => s.Feature == key))
            {
                if (selected != null && source.Organization != null && source.Organization != selected) continue;
                if (boundary != null && (source.RoleId is not Guid id || !boundary.RoleIds.Contains(id) ||
                    source.Organization is not Guid org || !boundary.OrganizationIds.Contains(org))) continue;
                foreach (var use in api.GetProperty("uses").EnumerateArray())
                {
                    if (use.GetProperty("resource").GetString() != resource ||
                        use.GetProperty("purpose").GetString() == "Visibility") continue;
                    var scope = RoleFeatures.ScopeKey(feature, operation, use);
                    var rule = source.Range(key, scope);
                    if (rule == null) continue;
                    if (boundary != null && policies.ContainsKey(rule) &&
                        !rules.Any(p => p.Scope == rule && boundary.PolicyIds.Contains(p.Id))) continue;
                    var matches = RowGrants.Range(context.Actor, selected, feature, scope, [source], context, policies)
                        .Compile(preferInterpretation: true)(row.Organization, row.Owner, row.Project, row.SubjectMember);
                    reasons.Add(new ExplanationReasonDto("source", matches ? "matched" : "outsideRange",
                        source.RoleName, feature, source.Organization, rule, source.Origin));
                }
            }
        }
    }

    public ExplanationDto Result(string outcome, string stage, string code,
        Dictionary<string, string>? fields = null, string[]? writableFields = null,
        Dictionary<string, string[]>? queryFields = null)
    {
        reasons.Add(new ExplanationReasonDto(stage, code));
        return new ExplanationDto(outcome, revision, reasons, fields ?? [], writableFields, queryFields);
    }
}
