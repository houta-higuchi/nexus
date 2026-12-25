using System.Net.Http.Headers;
using System.Text.Json;
using Nexus.File.Tasks;
using Nexus.File.Errors;
using Nexus.HttpClients.Authorization;
using Volo.Abp;
using Volo.Abp.Security.Claims;

namespace Nexus.File.HttpApi;

internal sealed class FileBatchRequest : IFileBatchRequest
{
    private static readonly JsonElement Entries = JsonSerializer.SerializeToElement(
        new[] { "Move", "Link", "Unlink", "AddTags", "RemoveTags", "Delete", "Restore" }.Select(action => new
        {
            operation = "Batch." + action, enabled = true,
            routes = new[] { new { method = "POST", path = "/api/file/tasks/batch",
                selector = new { source = "json", name = "operation", value = action, maxBytes = 65536 } } }
        }));

    private readonly IHttpContextAccessor _accessor;
    private readonly IHttpClientFactory _clients;
    private readonly IConfiguration _settings;

    public FileBatchRequest(IHttpContextAccessor accessor, IHttpClientFactory clients, IConfiguration settings)
    {
        _accessor = accessor;
        _clients = clients;
        _settings = settings;
    }

    public static async Task<int> MatchAsync(HttpContext http)
    {
        var (status, api) = await OperationRoutes.MatchAsync(http.Request, Entries, http.RequestAborted);
        if (status == 200) http.Items[typeof(FileBatchRequest)] = api.GetProperty("operation").GetString();
        return status;
    }

    public async Task<string> RequireAsync(Guid actor, string operation, Guid? existingTask, CancellationToken ct)
    {
        var http = _accessor.HttpContext ?? throw new BusinessException(FileTaskErrorCodes.Denied);
        var code = "Batch." + operation;
        if (http.User.FindFirst(AbpClaimTypes.UserId)?.Value != actor.ToString() ||
            !AuthenticationHeaderValue.TryParse(http.Request.Headers.Authorization, out var token) ||
            token.Parameter == null) throw new BusinessException(FileTaskErrorCodes.Denied);
        if (existingTask.HasValue)
        {
            if (!Guid.TryParse(http.Request.RouteValues["id"]?.ToString(), out var id) || id != existingTask ||
                http.Request.RouteValues["operation"]?.ToString() is not ("retry" or "resume"))
                throw new BusinessException(FileTaskErrorCodes.Denied);
        }
        else if (!http.Items.Remove(typeof(FileBatchRequest), out var matched) || !Equals(matched, code))
            throw new BusinessException(FileTaskErrorCodes.Denied);

        using var client = _clients.CreateClient("FileAuthorization");
        var result = await MachineAuthorization.AuthorizeUserAsync(client, _settings["File:Authorization:Service"] ?? "",
            token.Parameter, "File", code, code, _settings["File:Authorization:Revision"] ?? "", ct);
        if (result == 503) throw new BusinessException(UploadErrorCodes.SessionUnavailable);
        if (result != 200) throw new BusinessException(FileTaskErrorCodes.Denied);
        return token.Parameter;
    }
}
