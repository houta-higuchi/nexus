using System.Diagnostics.CodeAnalysis;
using Nexus.Domain.Shared.Authorization;
using System.Text.Json;
using Nexus.Iam.Errors;
using Volo.Abp;

namespace Nexus.Iam.Manifests;

internal static class ManifestPolicy
{
    public static void Validate(JsonElement manifest, string application, string module, bool upgrading = false)
    {
        Shape(manifest, "schemaVersion moduleVersion baseRevision features resources apis providers masks variables executors");
        Require(Text(manifest, "schemaVersion") == "1.0");
        Text(manifest, "moduleVersion");
        Text(manifest, "baseRevision");
        var providers = Codes(manifest, "providers");
        var masks = Codes(manifest, "masks");
        masks.UnionWith(FieldMasks.Names);
        Codes(manifest, "variables");
        Codes(manifest, "executors");
        var features = Named(manifest, "features");
        foreach (var feature in features.Values) Shape(feature, "code name");

        var resources = Named(manifest, "resources");
        var fields = new Dictionary<string, HashSet<string>>();
        foreach (var (code, resource) in resources)
        {
            // A mandatory policy cannot be accepted until its executor is available.
            Shape(resource, "code name classification parent organizationField relations fields");
            Require(Text(resource, "classification") is "controlled" or "shared" or "internal" or "inherited");
            Codes(resource, "relations");
            if (Text(resource, "classification") == "inherited") Text(resource, "parent");
            var chain = new HashSet<string> { code };
            var current = resource;
            while (current.TryGetProperty("parent", out var parent))
            {
                var key = StringValue(parent);
                Require(chain.Add(key) && resources.TryGetValue(key, out current));
            }

            var names = new HashSet<string>();
            var definitions = Items(resource, "fields");
            foreach (var field in definitions)
            {
                Shape(field, "code type classification provider mask sourceFields capabilities");
                Require(names.Add(Text(field, "code")));
                Require(Text(field, "type") is "id" or "string" or "decimal" or "integer" or "boolean" or "instant" or "date");
                Require(Text(field, "classification") is "ordinary" or "controlled" or "sensitive" or "protected");
                Reference(field, "provider", providers);
                Reference(field, "mask", masks);
                if (field.TryGetProperty("mask", out _)) Require(Text(field, "type") == "string");
                Codes(field, "capabilities");
            }
            foreach (var field in definitions)
                Require(Codes(field, "sourceFields").IsSubsetOf(names));
            Reference(resource, "organizationField", names);
            fields.Add(code, names);
        }

        var operations = new HashSet<string>();
        foreach (var api in Named(manifest, "apis").Values)
        {
            Shape(api, "code name operation mode subjects enabled routes uses description group contractRef requiredFeatures linkedFeatures entryKind");
            Require(operations.Add(Text(api, "operation")));
            foreach (var key in new[] { "group", "description", "contractRef" })
                if (api.TryGetProperty(key, out _)) Text(api, key);
            Require(api.TryGetProperty("enabled", out var enabled) && enabled.ValueKind is JsonValueKind.True or JsonValueKind.False);
            var mode = Text(api, "mode");
            Require(mode is "feature" or "application" or "authenticated" or "service" or "delegated" or "public");
            var subjects = Codes(api, "subjects");
            Require(subjects.Count > 0 && subjects.IsSubsetOf(["user", "service", "external", "factoryGateway", "device", "anonymous"]));
            Require(mode == "public" || !subjects.Contains("anonymous"));
            var linked = new HashSet<string>();
            if (api.TryGetProperty("linkedFeatures", out var expression)) Rule(expression, features, linked);
            if (api.TryGetProperty("requiredFeatures", out expression)) Rule(expression, features, new HashSet<string>());
            Require(mode != "feature" || linked.Count > 0);

            var uses = Items(api, "uses");
            // Task admission conveys no data rights. Only the approved tasks share their
            // module with separate data operations.
            var admission = api.TryGetProperty("entryKind", out var kind) && kind.GetString() == "task" &&
                (application, module, Text(api, "code")) is
                    ("Assistant", "Attachment", "Attachment.Run" or "Attachment.Purge") or
                    ("File", "FileAttachment", "FileAttachment.Expire") or
                    ("File", "FileStatistics", "FileStatistics.Expire");
            Require(admission ? !uses.Any() : resources.Count == 0 || uses.Any());
            var purposes = new HashSet<(string, string, string)>();
            foreach (var use in uses)
            {
                Shape(use, "resource action purpose fieldCeiling contributingFeatures previewOperations");
                var resource = Text(use, "resource");
                Require(fields.TryGetValue(resource, out var names));
                Require(purposes.Add((resource, Text(use, "action"), Text(use, "purpose"))));
                Require(Codes(use, "contributingFeatures").IsSubsetOf(linked));
                Codes(use, "previewOperations");
                Require(use.TryGetProperty("fieldCeiling", out var ceiling));
                foreach (var (name, access) in Members(ceiling))
                {
                    if (upgrading && !names.Contains(name)) throw new BusinessException(ManifestErrorCodes.Reference);
                    Require(names.Contains(name));
                    Shape(access, "read mask permissions");
                    var read = Text(access, "read");
                    Require(read is "hidden" or "masked" or "plain");
                    if (read == "masked") Text(access, "mask");
                    Reference(access, "mask", masks);
                    if (access.TryGetProperty("mask", out var configured))
                    {
                        var definition = resources[resource].GetProperty("fields").EnumerateArray()
                            .Single(f => Text(f, "code") == name);
                        Require(Text(definition, "type") == "string" &&
                            (!definition.TryGetProperty("mask", out var declared) || declared.GetString() == configured.GetString()));
                    }
                    Require(access.TryGetProperty("permissions", out _) &&
                        Codes(access, "permissions").IsSubsetOf(["write", "filter", "sort", "aggregate", "export"]));
                }
            }
        }
    }

    internal static void Routes(JsonElement api)
    {
        var kind = api.TryGetProperty("entryKind", out var value) ? StringValue(value) : "http";
        var routes = Items(api, "routes");
        Require(kind is "http" or "task" or "internal");
        Require((kind == "http") == routes.Any());
        foreach (var route in routes)
        {
            Shape(route, "method path parameterTypes selector");
            Require(Text(route, "method") is "GET" or "HEAD" or "POST" or "PUT" or "PATCH" or "DELETE" or "OPTIONS");
            Require(Text(route, "path").StartsWith('/'));
            if (route.TryGetProperty("parameterTypes", out var types))
                foreach (var type in Members(types).Values)
                    Require(StringValue(type) is "uuid" or "integer" or "segment");
            if (!route.TryGetProperty("selector", out var selector)) continue;
            Shape(selector, "source name value maxBytes");
            var source = Text(selector, "source");
            Require(source is "path" or "query" or "json");
            Text(selector, "name");
            Text(selector, "value");
            if (selector.TryGetProperty("maxBytes", out var size))
                Require(size.ValueKind == JsonValueKind.Number && size.TryGetInt32(out var limit) && limit > 0);
            else Require(source != "json");
        }
    }

    private static void Rule(JsonElement rule, Dictionary<string, JsonElement> features, HashSet<string> linked)
    {
        if (rule.ValueKind == JsonValueKind.String)
        {
            var code = StringValue(rule);
            Require(features.ContainsKey(code));
            linked.Add(code);
            return;
        }
        Shape(rule, "operator children");
        Require(Text(rule, "operator") is "and" or "or");
        var children = Items(rule, "children");
        Require(children.Any());
        foreach (var child in children) Rule(child, features, linked);
    }

    private static void Reference(JsonElement owner, string key, HashSet<string> allowed)
    {
        if (owner.TryGetProperty(key, out var value)) Require(allowed.Contains(StringValue(value)));
    }

    private static HashSet<string> Codes(JsonElement owner, string key)
    {
        var codes = new HashSet<string>();
        if (owner.TryGetProperty(key, out _))
            foreach (var item in Items(owner, key)) Require(codes.Add(StringValue(item)));
        return codes;
    }

    private static Dictionary<string, JsonElement> Named(JsonElement owner, string key)
    {
        var entries = new Dictionary<string, JsonElement>();
        foreach (var item in Items(owner, key))
        {
            Text(item, "name");
            Require(entries.TryAdd(Text(item, "code"), item));
        }
        return entries;
    }

    private static JsonElement.ArrayEnumerator Items(JsonElement owner, string key)
    {
        Require(owner.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Array);
        return value.EnumerateArray();
    }

    private static string Text(JsonElement owner, string key)
    {
        Require(owner.ValueKind == JsonValueKind.Object);
        Require(owner.TryGetProperty(key, out var value));
        return StringValue(value);
    }

    private static string StringValue(JsonElement value)
    {
        Require(value.ValueKind == JsonValueKind.String);
        var text = value.GetString();
        Require(!string.IsNullOrWhiteSpace(text) && text == text.Trim() && !text.Contains('\0'));
        return text;
    }

    private static Dictionary<string, JsonElement> Members(JsonElement item)
    {
        Require(item.ValueKind == JsonValueKind.Object);
        var entries = new Dictionary<string, JsonElement>();
        foreach (var property in item.EnumerateObject()) Require(entries.TryAdd(property.Name, property.Value));
        return entries;
    }

    private static void Shape(JsonElement item, string allowed)
    {
        var names = allowed.Split(' ');
        Require(Members(item).Keys.All(names.Contains));
    }

    private static void Require([DoesNotReturnIf(false)] bool condition)
    {
        if (!condition) throw new BusinessException(IamErrorCodes.InvalidRequest);
    }
}
