using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace Nexus.File.Assistant;

// Each assignment already carries the full IAM plan. Keep role, scope, client and purpose
// together when intersecting it with current File grants and the original private binding.
internal sealed class AssistantAccess
{
    public readonly Guid Tenant;
    public readonly Guid Actor;
    public readonly Guid Machine;
    public readonly string Client;
    public readonly JsonElement Call;
    private readonly JsonElement decision;
    private readonly IConfiguration config;

    public AssistantAccess(IConfiguration config, AssistantFileCall invocation)
    {
        this.config = config;
        Tenant = RequiredId(config["TenantId"]);
        decision = invocation.Decision;
        Call = decision.GetProperty("call");
        Actor = decision.GetProperty("subject").GetProperty("subjectId").GetGuid();
        Machine = decision.GetProperty("service").GetProperty("subjectId").GetGuid();
        Client = decision.GetProperty("service").GetProperty("clientId").GetString()!;
    }

    public static Guid RequiredId(string? value) => Guid.TryParseExact(value, "D", out var id) && id != Guid.Empty
        ? id : throw new AssistantFileFailure(503);

    public static string Fingerprint(object value) =>
        Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    private IEnumerable<(string Key, Guid? File, Guid? Version)> Grants(bool statistics)
    {
        foreach (var grant in config.GetSection("Grants").GetChildren())
        {
            var role = RequiredId(grant["RoleId"]);
            var scope = grant["Scope"] == "global" ? "global" : RequiredId(grant["Scope"]).ToString();
            var purposes = grant.GetSection("Purposes").GetChildren().Select(p => p.Value).ToArray();
            if (purposes.Length == 0 || !statistics && (grant["FileId"] != null || grant["VersionId"] != null))
                throw new AssistantFileFailure(503);
            foreach (var purpose in purposes)
            {
                if (statistics ? purpose != "statistics" :
                    purpose is not ("upload" or "qa" or "reuse" or "preview" or "download" or "history" or "result" or "cancel" or "replay"))
                    throw new AssistantFileFailure(503);
                var key = $"{role}/{scope}/{purpose}";
                if (statistics)
                {
                    yield return (key, RequiredId(grant["FileId"]), RequiredId(grant["VersionId"]));
                    continue;
                }
                yield return (key, null, null);
            }
        }
    }

    private HashSet<string> Party(string party)
    {
        var purpose = Call.GetProperty("purpose").GetString();
        return decision.GetProperty(party).GetProperty("assignments").EnumerateArray().Select(row =>
        {
            var role = row.GetProperty("roleId").GetGuid();
            var scope = row.GetProperty("organizationId").Deserialize<Guid?>()?.ToString() ?? "global";
            return $"{role}/{scope}/{purpose}";
        }).ToHashSet();
    }

    public HashSet<string> AttachmentGrants(JsonElement? original = null)
    {
        var keys = Grants(false).Select(g => g.Key).ToHashSet();
        foreach (var prefix in new[] { "Online", "Worker" })
        {
            if (config[prefix + "ClientId"] is { Length: > 0 } client)
                keys.Add($"client/{RequiredId(config[prefix + "RoleId"])}/{client}");
        }
        if (original.HasValue)
            keys.IntersectWith(original.Value.GetProperty("grants").EnumerateArray().Select(x => x.GetString()!));
        var serviceRole = decision.GetProperty("service").GetProperty("assignments")[0].GetProperty("roleId").GetGuid();
        if (!keys.Contains($"client/{serviceRole}/{Client}") ||
            !keys.Overlaps(Party("subject")) || !keys.Overlaps(Party("service")))
            throw new AssistantFileFailure(404);
        return keys;
    }

    public HashSet<(Guid File, Guid Version)> StatisticsGrants()
    {
        var rows = Grants(true).ToArray();
        if (rows.Length == 0) throw new AssistantFileFailure(503);
        var user = Party("subject");
        var service = Party("service");
        return rows.Where(g => user.Contains(g.Key)).Select(g => (g.File!.Value, g.Version!.Value))
            .Intersect(rows.Where(g => service.Contains(g.Key)).Select(g => (g.File!.Value, g.Version!.Value)))
            .ToHashSet();
    }
}
