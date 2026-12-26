using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Nexus.Domain.Shared.Authorization;

namespace Nexus.Iam.IntegrationTests.Authorization;

// Isolated reader for the single-branch Read examples. Validate the whole tree before reading rows.
internal static class PolicyReader
{
    public static JsonObject Read(JsonNode sample)
    {
        var decision = sample["decision"]!;
        var request = sample["request"]!;
        var manifest = sample["manifest"]!;
        if (request["schemaVersion"]!.ToString() != "1.0" || manifest["schemaVersion"]!.ToString() != "1.0" ||
            request["stage"]!.ToString() != "service" ||
            new[] { "api", "operation", "revision", "stage", "schemaVersion" }.Any(k => !JsonNode.DeepEquals(request[k], decision[k])))
            throw new InvalidDataException();
        var capabilities = request["capabilities"]!.AsArray().Select(c => c!.ToString()).ToHashSet();
        var plan = decision["plans"]!.AsArray().Single()!;
        var api = manifest["apis"]!.AsArray().Single(a => JsonNode.DeepEquals(a!["code"], decision["api"]))!;
        var use = api["uses"]!.AsArray().Single()!;
        if (!JsonNode.DeepEquals(api["operation"], decision["operation"]) || use["action"]!.ToString() != "Read" ||
            new[] { "resource", "action", "purpose" }.Any(k => !JsonNode.DeepEquals(plan[k], use[k])))
            throw new InvalidDataException();
        var ceiling = use["fieldCeiling"]!.AsObject();
        var resource = manifest["resources"]!.AsArray().Single(r => JsonNode.DeepEquals(r!["code"], plan["resource"]))!;
        var fields = resource["fields"]!.AsArray().ToDictionary(f => f!["code"]!.ToString(), f => f!);
        var branch = plan["branches"]!.AsArray().Single()!;
        var required = new HashSet<string>(StringComparer.Ordinal);
        var mandatory = Compile(plan["mandatory"]!);
        var matches = Compile(branch["condition"]!);
        var projection = new Dictionary<string, string?>();
        if (branch["fields"]!.AsObject().Any(pair => !ceiling.ContainsKey(pair.Key))) throw new InvalidDataException();
        foreach (var (key, limit) in ceiling)
        {
            var field = fields[key];
            var grant = branch["fields"]![key] ?? (field["classification"]!.ToString() == "ordinary" ? limit : null);
            if (grant == null || grant["read"]!.ToString() == "hidden") continue;
            var read = grant["read"]!.ToString();
            var mask = grant["mask"]?.ToString();
            if (read is not ("plain" or "masked") || field["classification"]!.ToString() == "protected" ||
                grant["permissions"]!.AsArray().Count != 0 ||
                limit!["read"]!.ToString() is "hidden" || read == "plain" && limit["read"]!.ToString() != "plain" ||
                read == "masked" && (mask != "Phone" || !capabilities.Contains("mask:" + mask) ||
                    (limit["mask"] ?? field["mask"])?.ToString() != mask)) throw new InvalidDataException();
            projection.Add(key, read == "masked" ? mask : null);
        }

        var result = new JsonObject();
        foreach (var (id, item) in sample["rows"]!.AsObject())
        {
            var row = item!.AsObject();
            if (required.Any(key => !row.ContainsKey(key))) throw new InvalidDataException();
            if (!mandatory(row) || !matches(row)) continue;
            var values = new JsonObject();
            foreach (var (key, mask) in projection)
            {
                if (!row.TryGetPropertyValue(key, out var value)) throw new InvalidDataException();
                values[key] = mask == null || value == null ? value?.DeepClone() : FieldMasks.Apply(mask, value.GetValue<string>());
            }
            result.Add(id, values);
        }
        return result;

        Func<JsonObject, bool> Compile(JsonNode node)
        {
            var type = node["type"]!.ToString();
            switch (type)
            {
                case "all": return _ => true;
                case "none": return _ => false;
                case "and" or "or" when capabilities.Contains(type):
                    var children = node["children"]!.AsArray().Select(child => Compile(child!)).ToArray();
                    if (children.Length == 0) throw new InvalidDataException();
                    return type == "and" ? row => children.All(test => test(row)) : row => children.Any(test => test(row));
                case "relation" when node["name"]!.ToString() == "projectMember" &&
                    capabilities.Contains("relation:projectMember") &&
                    resource["relations"]?.AsArray().Any(r => r!.ToString() == "projectMember") == true:
                    var projects = sample["projects"]?.AsArray().Select(p => p!.ToString()).ToHashSet()
                        ?? throw new InvalidDataException();
                    required.Add("projectId");
                    return row => row["projectId"]?.ToString() is { Length: > 0 } id && id != Guid.Empty.ToString() && projects.Contains(id);
                case "comparison" when capabilities.Contains(type):
                    var key = node["field"]!.ToString();
                    if (!fields.TryGetValue(key, out var field)) throw new InvalidDataException();
                    required.Add(key);
                    var op = node["operator"]!.ToString();
                    if (op is "isNull" or "isNotNull" && node["binding"] == null)
                        return row => (row[key] == null) == (op == "isNull");
                    var binding = plan["bindings"]![node["binding"]!.ToString()];
                    if (binding == null || !JsonNode.DeepEquals(field["type"], binding["type"]) || op is not ("eq" or "ne" or "in"))
                        throw new InvalidDataException();
                    var kind = field["type"]!.ToString();
                    var values = binding["values"]!.AsArray().Select(v => Parse(kind, v!)).ToArray();
                    if (op != "in" && values.Length != 1) throw new InvalidDataException();
                    return row => row[key] is { } value && values.Contains(Parse(kind, value)) != (op == "ne");
                default: throw new InvalidDataException();
            }
        }
    }

    private static object Parse(string type, JsonNode node)
    {
        var text = node.GetValue<string>();
        return type switch
        {
            "id" or "string" => text,
            "decimal" when Regex.IsMatch(text, @"\A-?[0-9]+(?:\.[0-9]+)?\z") => Normalize(text),
            "instant" when Regex.IsMatch(text, @"(?:Z|[+-][0-9]{2}:[0-9]{2})\z") =>
                DateTimeOffset.ParseExact(text, ["yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"],
                    CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal),
            _ => throw new InvalidDataException()
        };
    }

    private static string Normalize(string text)
    {
        var magnitude = text.TrimStart('-').TrimStart('0');
        if (magnitude.Contains('.')) magnitude = magnitude.TrimEnd('0').TrimEnd('.');
        return magnitude.Length == 0 ? "0" : text.StartsWith('-') ? "-" + magnitude : magnitude;
    }
}
