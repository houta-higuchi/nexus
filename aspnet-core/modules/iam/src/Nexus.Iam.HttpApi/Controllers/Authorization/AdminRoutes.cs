using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Controllers;
using Nexus.Application.Contracts.Authorization;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.HttpApi.Authorization;

internal sealed class AdminRoutes
{
    private readonly Dictionary<string, MethodInfo> actions = new Dictionary<string, MethodInfo>();
    private readonly string revision;
    private readonly JsonElement apis;

    public AdminRoutes(EndpointDataSource endpoints)
    {
        var entries = new List<object>();
        foreach (var endpoint in endpoints.Endpoints.OfType<RouteEndpoint>()
            .OrderBy(e => e.RoutePattern.RawText, StringComparer.Ordinal).ThenBy(e => e.DisplayName, StringComparer.Ordinal))
        {
            var action = endpoint.Metadata.GetMetadata<ControllerActionDescriptor>();
            var template = endpoint.RoutePattern.RawText;
            if (action == null || template == null || !template.StartsWith("api/iam/", StringComparison.Ordinal)
                || OperationPermissionAttribute.FindForImplementation<IApplicationService>(action.MethodInfo) == null)
                continue;

            var code = Code(action);
            actions.Add(code, action.MethodInfo);
            var method = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Single();
            var path = "/" + template.Replace(":guid}", "}", StringComparison.Ordinal);
            var parameterTypes = endpoint.RoutePattern.Parameters.ToDictionary(p => p.Name,
                p => p.ParameterPolicies.Any(c => c.Content == "guid") ? "uuid" : "segment");
            entries.Add(new
            {
                code, name = action.ActionName, operation = code, mode = "feature", subjects = new[] { "user" },
                enabled = true, routes = new[] { new { method, path, parameterTypes } }, uses = Array.Empty<object>()
            });
        }
        apis = JsonSerializer.SerializeToElement(entries);
        revision = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(apis)));
    }

    public static string Code(ControllerActionDescriptor action)
    {
        var contract = OperationPermissionAttribute.FindContract<IApplicationService>(action.MethodInfo);
        var declared = contract?.GetCustomAttribute<PermissionApiAttribute>();
        return declared != null && declared.Code.StartsWith("IAM.", StringComparison.Ordinal)
            ? declared.Code : $"IAM.{action.ControllerName}.{action.ActionName}";
    }

    public IResult Directory(long catalog) => Results.Ok(new { revision = Version(catalog), apis });

    public string Version(long catalog) => $"{revision}.{catalog}";

    public MethodInfo? Find(string code) => actions.GetValueOrDefault(code);
}
