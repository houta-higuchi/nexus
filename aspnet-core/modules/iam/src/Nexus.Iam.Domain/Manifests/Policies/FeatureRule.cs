using System.Text.Json;

namespace Nexus.Iam.Manifests;

public static class FeatureRule
{
    public static bool Allows(JsonElement api, string operation, IReadOnlySet<string> features, string subject = "user") =>
        api.ValueKind == JsonValueKind.Object && api.GetProperty("operation").GetString() == operation &&
        api.GetProperty("enabled").GetBoolean() && (api.GetProperty("mode").GetString() == "feature" ||
            subject != "user" && api.GetProperty("mode").GetString() == "service") &&
        api.GetProperty("subjects").EnumerateArray().Any(x => x.GetString() == subject) &&
        (!api.TryGetProperty("requiredFeatures", out var required) || Matches(required, features)) &&
        api.TryGetProperty("linkedFeatures", out var linked) && Matches(linked, features);

    public static IEnumerable<string> Leaves(JsonElement rule) => rule.ValueKind == JsonValueKind.String
        ? [rule.GetString()!] : rule.GetProperty("children").EnumerateArray().SelectMany(Leaves);

    public static bool MayExpand(JsonElement before, JsonElement after, IReadOnlySet<string> features)
    {
        var operation = after.GetProperty("operation").GetString()!;
        if (!Allows(after, operation, features)) return false;
        // An already reachable API may acquire a new data-contributing OR branch
        // or cease to require the intersection of two contributing features.
        return !Allows(before, operation, features) ||
            !JsonElement.DeepEquals(before.GetProperty("linkedFeatures"), after.GetProperty("linkedFeatures"));
    }

    private static bool Matches(JsonElement rule, IReadOnlySet<string> features)
    {
        if (rule.ValueKind == JsonValueKind.String) return features.Contains(rule.GetString()!);
        var children = rule.GetProperty("children").EnumerateArray();
        return children.Any() && rule.GetProperty("operator").GetString() switch
        {
            "or" => children.Any(child => Matches(child, features)),
            "and" => children.All(child => Matches(child, features)),
            _ => false
        };
    }
}
