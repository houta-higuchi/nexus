using System.Text.Json;
using Nexus.Application.Authorization;
using Nexus.Iam.Roles;
using Volo.Abp;
using Volo.Abp.Authorization;

namespace Nexus.Iam.Authorization;

public static class ServiceReadPlan
{
    // The caller supplies the effective, per-assignment field grants from the local decision.
    public static JsonElement Bind(JsonElement manifest, JsonElement use, IReadOnlyDictionary<string, FieldRead> reads,
        RowCondition policy, RowContext context, Guid assignment, IReadOnlySet<string> capabilities)
    {
        var resource = use.GetProperty("resource").GetString();
        var definition = manifest.GetProperty("resources").EnumerateArray().Single(r => r.GetProperty("code").GetString() == resource);
        if (definition.GetProperty("classification").GetString() != "controlled" ||
            !definition.TryGetProperty("organizationField", out var org) || org.GetString() != "organizationId" ||
            !manifest.TryGetProperty("variables", out var variables) || use.GetProperty("action").GetString() != "Read")
            throw new AbpAuthorizationException();

        var mapped = definition.GetProperty("fields").EnumerateArray().ToDictionary(f => f.GetProperty("code").GetString()!);
        var declared = variables.EnumerateArray().Select(v => v.GetString()!).ToHashSet(StringComparer.Ordinal);
        JsonElement condition, bindings;
        try
        {
            (condition, bindings) = policy.BindProtocol(context, assignment);
        }
        catch (BusinessException)
        {
            throw new AbpAuthorizationException();
        }
        if (bindings.EnumerateObject().Any(b => !declared.Contains(b.Name)))
            throw new AbpAuthorizationException();
        Validate(condition);

        var fields = new Dictionary<string, object>();
        foreach (var field in use.GetProperty("fieldCeiling").EnumerateObject())
        {
            if (!reads.TryGetValue(field.Name, out var access) || !mapped.TryGetValue(field.Name, out var mapping) ||
                field.Value.GetProperty("permissions").GetArrayLength() != 0)
                throw new AbpAuthorizationException();
            var (read, mask) = access.Describe();
            if (mask != null && (!capabilities.Contains("mask:" + mask) ||
                !(field.Value.TryGetProperty("mask", out var registered) || mapping.TryGetProperty("mask", out registered)) ||
                registered.GetString() != mask)) throw new AbpAuthorizationException();
            var permissions = Array.Empty<string>();
            fields.Add(field.Name, mask == null ? new { read, permissions } : new { read, mask, permissions });
        }
        return JsonSerializer.SerializeToElement(new
        {
            resource, action = "Read", purpose = use.GetProperty("purpose"), mandatory = new { type = "all" },
            bindings, branches = new[] { new { id = "1", condition, fields } }
        });

        void Validate(JsonElement node)
        {
            var type = node.GetProperty("type").GetString()!;
            if (type == "relation")
            {
                if (!BusinessOptions.MemberDeclared(definition) || !capabilities.Contains("relation:projectMember") ||
                    !HasId("projectId")) throw new AbpAuthorizationException();
                return;
            }
            if (!capabilities.Contains(type)) throw new AbpAuthorizationException();
            if (type == "comparison")
            {
                if (!HasId(node.GetProperty("field").GetString()!)) throw new AbpAuthorizationException();
                return;
            }
            foreach (var child in node.GetProperty("children").EnumerateArray()) Validate(child);
        }

        bool HasId(string field) => mapped.TryGetValue(field, out var value) && value.GetProperty("type").GetString() == "id";
    }
}
