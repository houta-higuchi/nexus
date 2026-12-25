using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace Nexus.HttpClients.Authorization;

public static class OperationRoutes
{
    public static async ValueTask<(int Status, JsonElement Api)> MatchAsync(
        HttpRequest request, JsonElement apis, CancellationToken ct)
    {
        var segments = request.Path.Value!.Split('/');
        List<(JsonElement Api, JsonElement Selector, int Limit)>? json = null;
        var status = 404;
        JsonElement selected = default;
        foreach (var api in apis.EnumerateArray())
        foreach (var route in api.GetProperty("routes").EnumerateArray())
        {
            if (route.GetProperty("method").GetString() != request.Method ||
                !MatchesPath(route, segments, out var pathValue)) continue;
            if (route.TryGetProperty("selector", out var selector))
            {
                status = 400;
                var name = selector.GetProperty("name").GetString()!;
                var source = selector.GetProperty("source").GetString();
                if (source == "json")
                {
                    var limit = selector.GetProperty("maxBytes").GetInt32();
                    if (limit < 1) return (503, default);
                    json ??= [];
                    json.Add((api, selector, limit));
                    continue;
                }
                var value = source switch
                {
                    "path" => pathValue,
                    "query" when request.Query.TryGetValue(name, out var values) && values.Count == 1 => values[0],
                    _ => null
                };
                if (value == null || value != selector.GetProperty("value").GetString()) continue;
            }
            if (selected.ValueKind != JsonValueKind.Undefined) return (503, default);
            selected = api;
        }
        if (json != null)
        {
            if (selected.ValueKind != JsonValueKind.Undefined) return (503, default);
            var name = json[0].Selector.GetProperty("name").GetString()!;
            if (json.Any(x => x.Selector.GetProperty("name").GetString() != name)) return (503, default);
            var (value, length) = await ReadEnumAsync(request, name, json.Max(x => x.Limit), ct);
            if (value == null) return (400, default);
            foreach (var candidate in json)
            {
                if (candidate.Selector.GetProperty("value").GetString() != value || length > candidate.Limit) continue;
                if (selected.ValueKind != JsonValueKind.Undefined) return (503, default);
                selected = candidate.Api;
            }
        }
        if (selected.ValueKind == JsonValueKind.Undefined) return (status, default);
        if (!selected.GetProperty("enabled").GetBoolean()) return (403, default);
        // A forwarded operation may narrow the local match, never select or authorize one.
        if (request.Headers.TryGetValue("X-Nexus-Operation", out var operation) &&
            (operation.Count != 1 || operation[0] != selected.GetProperty("operation").GetString()))
            return (403, default);
        return (200, selected);
    }

    private static async ValueTask<(string? Value, long Length)> ReadEnumAsync(
        HttpRequest request, string name, int limit, CancellationToken ct)
    {
        if (request.ContentLength > limit || !request.HasJsonContentType() || request.Headers.ContentEncoding.Count != 0)
            return default;
        var charset = request.GetTypedHeaders().ContentType?.Charset.Value;
        if (charset != null && !string.Equals(charset.Trim('"'), "utf-8", StringComparison.OrdinalIgnoreCase))
            return default;

        // Bound unknown-length streams too. Probe at most one extra byte, then rewind for YARP or model binding.
        request.EnableBuffering();
        var body = request.Body;
        if (body.Position != 0) return default;
        try
        {
            var chunk = new byte[Math.Min(limit, 8192)];
            long length = 0;
            while (length <= limit)
            {
                var count = (int)Math.Min(chunk.Length, limit + 1L - length);
                var read = await body.ReadAsync(chunk.AsMemory(0, count), ct);
                if (read == 0) break;
                length += read;
            }
            if (length > limit) return default;
            body.Position = 0;
            using var document = await JsonDocument.ParseAsync(body, cancellationToken: ct);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return default;
            string? value = null;
            foreach (var field in document.RootElement.EnumerateObject())
            {
                if (!string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                if (value != null || field.Value.ValueKind != JsonValueKind.String) return default;
                value = field.Value.GetString();
            }
            return (value, length);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            return default;
        }
        finally
        {
            body.Position = 0;
        }
    }

    private static bool MatchesPath(JsonElement route, string[] segments, out string? pathValue)
    {
        pathValue = null;
        var template = route.GetProperty("path").GetString()!.Split('/');
        if (template.Length != segments.Length) return false;
        for (var i = 0; i < template.Length; i++)
        {
            var part = template[i];
            var value = segments[i];
            if (!part.StartsWith('{'))
            {
                if (!string.Equals(part, value, StringComparison.OrdinalIgnoreCase)) return false;
                continue;
            }
            var tokens = part[1..^1].Split(':');
            var name = tokens[0];
            var type = tokens.Length > 1 ? tokens[1] :
                route.TryGetProperty("parameterTypes", out var types) && types.TryGetProperty(name, out var parameter)
                    ? parameter.GetString() : "segment";
            if (value.Length == 0 || value.Contains('%') || value.Contains('\\') || value is "." or "..") return false;
            if (type switch
            {
                "guid" or "uuid" => !Guid.TryParseExact(value, "D", out _),
                "int" or "long" or "integer" => !long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _),
                "segment" => false,
                _ => true
            }) return false;
            if (route.TryGetProperty("selector", out var selector) && selector.GetProperty("name").GetString() == name)
                pathValue = value;
        }
        return true;
    }
}
