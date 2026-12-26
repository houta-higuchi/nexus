using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing.Patterns;

namespace Nexus.HttpApi.Authorization;

internal static class ManifestRoute
{
    public static object Describe(RouteEndpoint endpoint, MethodInfo? handler)
    {
        var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods;
        if (methods is not [var method] || method is not ("GET" or "POST" or "PUT" or "PATCH" or "DELETE" or "OPTIONS" or "HEAD"))
            throw new InvalidOperationException($"缺少唯一的 HTTP 方法 {endpoint.DisplayName}");

        var segments = new List<string>();
        var parameterTypes = new Dictionary<string, string>();
        foreach (var segment in endpoint.RoutePattern.PathSegments)
        {
            if (segment.Parts is [RoutePatternLiteralPart literal])
            {
                segments.Add(literal.Content);
                continue;
            }
            if (segment.Parts is not [RoutePatternParameterPart parameter] || parameter.IsOptional ||
                parameter.Default != null || parameter.IsCatchAll)
                throw new InvalidOperationException($"不支持的路径段 {endpoint.DisplayName}");

            var argument = handler?.GetParameters().SingleOrDefault(p =>
                string.Equals(p.GetCustomAttribute<FromRouteAttribute>()?.Name ?? p.Name, parameter.Name,
                    StringComparison.OrdinalIgnoreCase));
            var type = argument?.ParameterType;
            parameterTypes.Add(parameter.Name, parameter.ParameterPolicies switch
            {
                [{ Content: "guid" }] when type == typeof(Guid) => "uuid",
                [{ Content: "int" }] when type == typeof(int) => "integer",
                [{ Content: "long" }] when type == typeof(long) => "integer",
                [] when type == typeof(string) => "segment",
                _ => throw new InvalidOperationException($"路径参数缺少类型或映射不符 {endpoint.DisplayName} {parameter.Name}")
            });
            segments.Add("{" + parameter.Name + "}");
        }
        var path = "/" + string.Join('/', segments);
        return parameterTypes.Count == 0 ? new { method, path } : new { method, path, parameterTypes };
    }
}
