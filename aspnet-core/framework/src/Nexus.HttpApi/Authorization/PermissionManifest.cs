using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Controllers;
using Nexus.Application.Contracts.Authorization;
using Nexus.Domain.Shared.Authorization;
using Volo.Abp.Application.Services;

namespace Nexus.HttpApi.Authorization;

public static class PermissionManifest
{
    public static JsonElement Discover(IEndpointRouteBuilder app, string prefix, string moduleVersion,
        string baseRevision, IReadOnlyDictionary<string, string> featureNames,
        IEnumerable<(Type Entity, IEnumerable<string> Properties)> mappings)
    {
        var features = featureNames.OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(pair => new { code = Text(pair.Key), name = Text(pair.Value) });
        var resources = new SortedDictionary<string, object>(StringComparer.Ordinal);
        var mapped = new Dictionary<string, HashSet<string>>();
        var entities = new Dictionary<string, (Type Entity, PermissionResourceAttribute Resource, HashSet<string> Properties)>();
        foreach (var (entity, properties) in mappings)
        {
            var resource = entity.GetCustomAttribute<PermissionResourceAttribute>();
            if (resource?.Classification is not ("controlled" or "shared" or "internal" or "inherited") ||
                (resource.Classification == "inherited") != (resource.Parent != null))
                throw new InvalidOperationException($"实体未分类或继承声明不完整 {entity}");
            var code = Text(resource.Code);
            var name = Text(resource.Name);
            var classification = resource.Classification;
            var columns = properties.ToHashSet();
            if (!entities.TryAdd(code, (entity, resource, columns)))
                throw new InvalidOperationException($"资源重复 {code}");
            var fields = DescribeFields(entity, columns);
            mapped.Add(code, fields.Keys.ToHashSet());
            resources.Add(code, resource.Parent == null
                ? new { code, name, classification, fields = fields.Values }
                : new { code, name, classification, parent = resource.Parent, fields = fields.Values });
        }

        foreach (var (code, mapping) in entities)
        {
            var seen = new HashSet<string>();
            string? current = code;
            while (current != null)
            {
                if (!seen.Add(current) || !entities.TryGetValue(current, out var entry))
                    throw new InvalidOperationException($"资源继承缺少映射或存在循环 {code}");
                current = entry.Resource.Parent;
            }

            var resource = mapping.Resource;
            if (resource.Parent == null) continue;
            var parent = entities[resource.Parent];
            if (resource.ForeignKey == null || !mapping.Properties.Contains(resource.ForeignKey) ||
                resource.ParentKey == null || !parent.Properties.Contains(resource.ParentKey) ||
                mapping.Entity.GetProperty(resource.ForeignKey) is not { } foreignKey ||
                parent.Entity.GetProperty(resource.ParentKey) is not { } parentKey ||
                (Nullable.GetUnderlyingType(foreignKey.PropertyType) ?? foreignKey.PropertyType) != parentKey.PropertyType)
                throw new InvalidOperationException($"资源继承关联键未映射或类型不匹配 {code}");
        }
        var operations = new HashSet<string>();
        var apis = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (var endpoint in app.DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>())
        {
            var path = "/" + endpoint.RoutePattern.RawText?.TrimStart('/');
            if (!new PathString(path).StartsWithSegments(prefix.TrimEnd('/'))) continue;
            var action = endpoint.Metadata.GetMetadata<ControllerActionDescriptor>();
            var contract = action == null ? null : OperationPermissionAttribute.FindContract<IApplicationService>(action.MethodInfo);
            // MVC 只允许契约声明。Minimal API 直接在真实端点上声明。
            var api = action == null ? endpoint.Metadata.GetOrderedMetadata<PermissionApiAttribute>().SingleOrDefault()
                : contract?.GetCustomAttribute<PermissionApiAttribute>();
            var permission = action == null ? endpoint.Metadata.GetOrderedMetadata<OperationPermissionAttribute>().SingleOrDefault()
                : contract?.GetCustomAttribute<OperationPermissionAttribute>();
            if (api == null || permission == null || !operations.Add(Text(api.Operation)) || apis.ContainsKey(Text(api.Code)))
                throw new InvalidOperationException($"操作声明缺失或重复 {path}");
            var linked = permission.Permissions.Order(StringComparer.Ordinal).ToArray();
            if (linked.Length == 0 || linked.Distinct().Count() != linked.Length || !linked.All(featureNames.ContainsKey))
                throw new InvalidOperationException($"缺少功能映射或功能重复 {path}");
            var uses = action == null ? endpoint.Metadata.GetOrderedMetadata<ResourceUseAttribute>()
                : contract!.GetCustomAttributes<ResourceUseAttribute>().ToArray();
            var route = ManifestRoute.Describe(endpoint, action?.MethodInfo ?? endpoint.Metadata.GetMetadata<MethodInfo>());
            apis.Add(api.Code, new
            {
                code = api.Code, name = Text(api.Name), operation = api.Operation, mode = "feature",
                subjects = new[] { "user" }, enabled = true, routes = new[] { route },
                linkedFeatures = linked.Length == 1 ? (object)linked[0] : new { @operator = "and", children = linked },
                uses = DescribeUses(uses, mapped, linked, path)
            });
        }
        if (apis.Count == 0) throw new InvalidOperationException($"没有找到模块端点 {prefix}");
        return JsonSerializer.SerializeToElement(new
        {
            schemaVersion = "1.0", moduleVersion = Text(moduleVersion), baseRevision = Text(baseRevision),
            features, resources = resources.Values, apis = apis.Values
        });
    }

    private static SortedDictionary<string, object> DescribeFields(Type entity, HashSet<string> properties)
    {
        var fields = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (var property in entity.GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            var field = property.GetCustomAttribute<PermissionFieldAttribute>();
            if (field == null) continue;
            var code = Text(field.Code);
            var classification = field.Classification;
            if (!properties.Contains(property.Name) || fields.ContainsKey(code) ||
                classification is not ("ordinary" or "controlled" or "sensitive" or "protected"))
                throw new InvalidOperationException($"字段映射缺失、重复或分类无效 {entity}.{code}");
            var clr = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            var type = clr == typeof(Guid) ? "id" :
                clr == typeof(string) ? "string" :
                clr == typeof(decimal) ? "decimal" :
                clr == typeof(int) || clr == typeof(long) ? "integer" :
                clr == typeof(bool) ? "boolean" :
                clr == typeof(DateOnly) ? "date" :
                clr == typeof(DateTimeOffset) ? "instant" :
                throw new InvalidOperationException($"字段类型不支持 {entity}.{code}");
            if (field.Mask != null && (type != "string" || !FieldMasks.Names.Contains(field.Mask)))
                throw new InvalidOperationException($"字段掩码无效 {entity}.{code}");
            fields.Add(code, field.Mask == null ? new { code, type, classification } :
                new { code, type, classification, mask = field.Mask });
        }
        return fields;
    }

    private static string Text(string value) =>
        !string.IsNullOrWhiteSpace(value) && value == value.Trim() && !value.Contains('\0') ? value :
            throw new InvalidOperationException($"无效的清单声明 {value}");

    private static IEnumerable<object> DescribeUses(IReadOnlyList<ResourceUseAttribute> uses,
        Dictionary<string, HashSet<string>> mapped, string[] linked, string path)
    {
        if (uses.Count == 0) throw new InvalidOperationException($"缺少资源用途 {path}");
        var purposes = new HashSet<(string, string, string)>();
        foreach (var use in uses)
        {
            if (!purposes.Add((Text(use.Resource), Text(use.Action), Text(use.Purpose))) ||
                !mapped.TryGetValue(use.Resource, out var fields) ||
                !Subset(use.ReadFields, fields) || !Subset(use.WriteFields, fields) ||
                !Subset(use.FilterFields, use.ReadFields) || !Subset(use.SortFields, use.ReadFields) ||
                !Subset(use.AggregateFields, use.ReadFields) ||
                use.Action != "Read" && (use.FilterFields.Length + use.SortFields.Length + use.AggregateFields.Length > 0) ||
                !Subset(use.ExportFields, use.ReadFields) || use.ExportFields.Length > 0 && use.Action != "Export" ||
                !Subset(use.ContributingFeatures, linked))
                throw new InvalidOperationException($"用途或字段映射不符 {path} {use.Resource}.{use.Purpose}");
            var description = new Dictionary<string, object>
            {
                ["resource"] = use.Resource, ["action"] = use.Action, ["purpose"] = use.Purpose,
                ["contributingFeatures"] = use.ContributingFeatures.Order(StringComparer.Ordinal),
                ["fieldCeiling"] = use.ReadFields.Union(use.WriteFields).ToDictionary(field => field, field => new
                {
                    read = use.ReadFields.Contains(field) ? "plain" : "hidden",
                    permissions = (use.WriteFields.Contains(field) ? new[] { "write" } : Array.Empty<string>())
                        .Concat(use.FilterFields.Contains(field) ? ["filter"] : [])
                        .Concat(use.SortFields.Contains(field) ? ["sort"] : [])
                        .Concat(use.AggregateFields.Contains(field) ? ["aggregate"] : [])
                        .Concat(use.ExportFields.Contains(field) ? ["export"] : [])
                })
            };
            if (use.PreviewOperations.Length > 0)
                description["previewOperations"] = use.PreviewOperations.Select(Text).Distinct().Order(StringComparer.Ordinal);
            yield return description;
        }
    }

    private static bool Subset(string[] values, IEnumerable<string> allowed) =>
        values != null && values.Distinct().Count() == values.Length && !values.Except(allowed).Any();
}
