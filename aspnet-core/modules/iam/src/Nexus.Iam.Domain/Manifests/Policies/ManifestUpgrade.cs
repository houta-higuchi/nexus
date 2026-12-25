using System.Text.Json;
using System.Text.Json.Nodes;
using Nexus.Iam.Errors;
using Volo.Abp;

namespace Nexus.Iam.Manifests;

internal static class ManifestUpgrade
{
    private static readonly string[] Groups = ["features", "resources", "apis"];

    public static (string? Overrides, string[] Retired) Review(
        JsonElement next, string module, IReadOnlyList<PermissionManifest> active)
    {
        var current = active.SingleOrDefault(x => x.Module == module);
        var others = active.Where(x => x.Module != module).Select(x => x.Read()).ToArray();
        PermissionManifest.ValidateRoutes(others.Append(next));

        var incoming = Keys(next).ToHashSet();
        if (others.SelectMany(Keys).Any(incoming.Contains) ||
            active.SelectMany(x => x.Retired ?? []).Any(incoming.Contains))
            throw new BusinessException(IamErrorCodes.DuplicateRecord);
        if (current == null) return (null, []);

        var previous = current.Read();
        var retired = (current.Retired ?? []).Union(Keys(previous).Except(incoming)).ToArray();
        var overrides = JsonNode.Parse(current.Overrides ?? "{}")!.AsObject();
        var oldFeatures = Named(previous, "features");
        var features = Named(next, "features");
        var oldApis = Named(previous, "apis");
        var apis = Named(next, "apis");
        foreach (var (code, api) in apis)
        {
            if (overrides[code]?["linkedFeatures"] is { } rule &&
                Leaves(JsonSerializer.SerializeToElement(rule)).Any(feature => !features.ContainsKey(feature)))
                throw new BusinessException(ManifestErrorCodes.Override);
            if (overrides[code]?["subjects"] is JsonArray subjects &&
                subjects.Any(x => !Subjects(api).Contains(x!.GetValue<string>())))
                throw new BusinessException(ManifestErrorCodes.Override);

            if (!oldApis.TryGetValue(code, out var before))
            {
                // A new API may start enabled only behind entirely new features.
                if (api.GetProperty("enabled").GetBoolean() &&
                    (api.GetProperty("mode").GetString() != "feature" ||
                    Leaves(api.GetProperty("linkedFeatures")).Any(oldFeatures.ContainsKey)))
                    throw new BusinessException(ManifestErrorCodes.Expansion);
                continue;
            }

            // Route and presentation changes are independent of operation identity.
            if (!Subjects(api).IsSubsetOf(Subjects(before)) ||
                api.GetProperty("enabled").GetBoolean() && !before.GetProperty("enabled").GetBoolean() ||
                !Same(before, api, "operation", "mode", "entryKind", "requiredFeatures", "linkedFeatures", "uses"))
                throw new BusinessException(ManifestErrorCodes.Expansion);
        }
        foreach (var code in oldApis.Keys.Except(apis.Keys)) overrides.Remove(code);

        var oldResources = Named(previous, "resources");
        foreach (var (code, resource) in Named(next, "resources"))
        {
            if (!oldResources.TryGetValue(code, out var before)) continue;
            if (!Same(before, resource, "classification", "parent", "organizationField"))
                throw new BusinessException(ManifestErrorCodes.Expansion);
            var fields = Named(resource, "fields");
            foreach (var (name, field) in Named(before, "fields"))
            {
                if (!fields.TryGetValue(name, out var definition))
                {
                    if (oldApis.Values.SelectMany(x => x.GetProperty("uses").EnumerateArray()).Any(use =>
                        use.GetProperty("resource").GetString() == code &&
                        use.GetProperty("fieldCeiling").TryGetProperty(name, out _)))
                        throw new BusinessException(ManifestErrorCodes.Reference);
                }
                else if (!JsonElement.DeepEquals(field, definition))
                    throw new BusinessException(ManifestErrorCodes.Expansion);
            }
        }
        return (overrides.ToJsonString(), retired);
    }

    private static bool Same(JsonElement before, JsonElement after, params string[] keys) => keys.All(key =>
        before.TryGetProperty(key, out var left)
            ? after.TryGetProperty(key, out var right) && JsonElement.DeepEquals(left, right)
            : !after.TryGetProperty(key, out _));

    private static IEnumerable<string> Leaves(JsonElement rule) => rule.ValueKind == JsonValueKind.String
        ? [rule.GetString()!] : rule.GetProperty("children").EnumerateArray().SelectMany(Leaves);

    private static IEnumerable<string> Keys(JsonElement manifest) =>
        Groups.SelectMany(group => Named(manifest, group).Keys.Select(code => group + ":" + code));

    private static Dictionary<string, JsonElement> Named(JsonElement owner, string property) =>
        owner.GetProperty(property).EnumerateArray().ToDictionary(x => x.GetProperty("code").GetString()!);

    public static HashSet<string> Subjects(JsonElement api) =>
        api.GetProperty("subjects").EnumerateArray().Select(x => x.GetString()!).ToHashSet();
}
