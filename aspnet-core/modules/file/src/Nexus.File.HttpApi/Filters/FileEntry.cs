using Microsoft.AspNetCore.Mvc.Controllers;
using Nexus.File.HttpApi.Files;
using Nexus.File.HttpApi.Tasks;
using Nexus.File.HttpApi.Uploads;
using Nexus.File.Permissions;
using Nexus.HttpClients.Authorization;

namespace Nexus.File.HttpApi;

internal sealed class FileEntry : IFileEntry
{
    private readonly IHttpContextAccessor _accessor;

    public FileEntry(IHttpContextAccessor accessor)
    {
        _accessor = accessor;
    }

    public Guid? GetActor() => _accessor.HttpContext?.Items[typeof(FileEntry)] as Guid?;

    public string? GetOperation() => _accessor.HttpContext?.Items[typeof(IFileEntry)] as string;

    public IReadOnlyCollection<Guid>? GetFileIds() =>
        _accessor.HttpContext?.Items[typeof(IFileReadGrants)] as IReadOnlyCollection<Guid>;

    internal static void Bind(HttpContext http, Guid? actor, string operation)
    {
        http.Items[typeof(FileEntry)] = actor;
        http.Items[typeof(IFileEntry)] = operation;
    }

    internal static async Task<int> CheckAsync(HttpContext http, ControllerActionDescriptor action, Guid actor,
        string token, IHttpClientFactory clients, IConfiguration settings, IEnumerable<IFileReadGrants> readers)
    {
        if (action.ControllerTypeInfo.AsType() == typeof(FileTaskController) &&
            action.MethodInfo.Name == nameof(FileTaskController.BatchAsync))
        {
            // FileBatchRequest independently checks the selector and IAM at submission.
            Bind(http, actor, "File.FileTask.Batch");
            return 200;
        }
        if (settings["File:Authorization:Migration"] != "Transfer") return 403;
        var method = action.MethodInfo.Name;
        var controller = action.ControllerTypeInfo.AsType();
        string? operation = null;
        if (controller == typeof(UploadController))
            operation = "File.Upload." + method[..^5];
        else if (controller == typeof(FileTaskController) && method == nameof(FileTaskController.GetAsync))
            operation = "File.FileTask.Get";
        else if (controller == typeof(FileController) && method is nameof(FileController.GetListAsync) or nameof(FileController.GetAsync))
            operation = method == nameof(FileController.GetListAsync) ? "File.File.List" : "File.File.Get";
        else if (controller == typeof(VersionController) && method == nameof(VersionController.DownloadAsync))
            operation = http.Request.RouteValues.ContainsKey("versionId") ? "File.Version.DownloadVersion" : "File.Version.Download";
        if (operation == null || http.Request.Headers.TryGetValue("X-Nexus-Operation", out var forwarded) &&
            (forwarded.Count != 1 || forwarded[0] != operation)) return 403;
        using var client = clients.CreateClient("FileAuthorization");
        var status = await MachineAuthorization.AuthorizeUserAsync(client, settings["File:Authorization:Service"] ?? "",
            token, "File", operation, operation, settings["File:Authorization:Revision"] ?? "", http.RequestAborted);
        if (status != 200) return status;
        if (controller == typeof(FileController) || controller == typeof(VersionController))
        {
            var sources = readers.ToArray();
            if (sources.Length != 1) return 403;
            var grants = await sources[0].ResolveAsync(actor, operation, http.RequestAborted);
            if (grants == null) return 403;
            var ids = grants.Distinct().ToArray();
            if (operation != "File.File.List" && (!Guid.TryParse(http.Request.RouteValues["fileId"]?.ToString(), out var id)
                || !ids.Contains(id))) return 403;
            http.Items[typeof(IFileReadGrants)] = Array.AsReadOnly(ids);
        }
        Bind(http, actor, operation);
        return status;
    }
}
