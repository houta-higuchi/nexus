using Nexus.File.Permissions;
using Nexus.Domain.Shared.Localization;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;
using Nexus.File.Errors;
using Nexus.File.HttpApi.Uploads;
using Nexus.File.Uploads;
using Volo.Abp;
using Volo.Abp.AspNetCore.ExceptionHandling;
using Volo.Abp.Http;
using Volo.Abp.Security.Claims;

namespace Nexus.File.HttpApi;

public sealed class FileSessionFilter : IAsyncAuthorizationFilter, IAlwaysRunResultFilter
{
    private readonly ErrorMessages<NexusFileDomainSharedModule> _messages;
    private readonly IExceptionToErrorInfoConverter _errors;
    private readonly IHttpClientFactory _clients;
    private readonly UploadOptions _uploads;
    private readonly IConfiguration _configuration;
    private readonly IEnumerable<IFileReadGrants> _readers;

    public FileSessionFilter(IHttpClientFactory clients, IOptions<UploadOptions> uploads, IConfiguration configuration,
        IEnumerable<IFileReadGrants> readers, IExceptionToErrorInfoConverter errors, ErrorMessages<NexusFileDomainSharedModule> messages)
    {
        _readers = readers;
        _messages = messages;
        _errors = errors;
        _clients = clients;
        _uploads = uploads.Value;
        _configuration = configuration;
    }

    public void OnResultExecuting(ResultExecutingContext context)
    {
        var response = context.Result switch
        {
            ObjectResult { Value: RemoteServiceErrorResponse result } => result,
            JsonResult { Value: RemoteServiceErrorResponse result } => result,
            _ => null
        };
        if (response?.Error?.Code is string code && code.StartsWith("Nexus.File:", StringComparison.Ordinal))
            response.Error.Message = _messages.Get(code);
    }

    public void OnResultExecuted(ResultExecutedContext context)
    {
    }

    private JsonResult Unavailable()
    {
        var error = _errors.Convert(new BusinessException(UploadErrorCodes.SessionUnavailable));
        return new JsonResult(new RemoteServiceErrorResponse(error)) { StatusCode = 503 };
    }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        http.Response.Headers.CacheControl = "no-store";
        if (!http.Request.Headers.ContainsKey("Authorization") && _uploads.AllowAnonymous &&
            context.ActionDescriptor is ControllerActionDescriptor action && action.ControllerTypeInfo.AsType() == typeof(UploadController))
        {
            FileEntry.Bind(http, null, "File.Upload." + action.MethodInfo.Name[..^5]);
            return;
        }

        if (!AuthenticationHeaderValue.TryParse(http.Request.Headers.Authorization, out var token) ||
            !token.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) || token.Parameter == null)
        {
            context.Result = new UnauthorizedResult();
            return;
        }
        if (!Uri.TryCreate(_configuration["Issuer"], UriKind.Absolute, out var issuer) ||
            issuer.Scheme != "https" || issuer.UserInfo.Length > 0)
        {
            context.Result = Unavailable();
            return;
        }

        var ct = http.RequestAborted;
        try
        {
            var actionDescriptor = context.ActionDescriptor as ControllerActionDescriptor;
            var retirement = actionDescriptor?.ControllerTypeInfo.AsType() == typeof(FileReads.RetirementController);
            var indexRead = retirement || actionDescriptor?.ControllerTypeInfo.AsType() == typeof(FileReads.IndexScopeController) ||
                actionDescriptor?.ControllerTypeInfo.AsType() == typeof(FileReads.IndexReadController);
            var index = indexRead || context.ActionDescriptor is ControllerActionDescriptor route &&
                route.ControllerTypeInfo.AsType() == typeof(VersionGrants.VersionGrantController) &&
                route.MethodInfo.Name == nameof(VersionGrants.VersionGrantController.IndexAsync);
            using var client = _clients.CreateClient("Issuer");
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(issuer,
                index ? "/auth/session?machine=true&application=File" : "/auth/session?application=File"));
            request.Headers.Authorization = token;
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                context.Result = (int)response.StatusCode is 401 or 403
                    ? new StatusCodeResult((int)response.StatusCode)
                    : Unavailable();
                return;
            }
            var identity = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            if (index)
            {
                var clientId = _configuration[retirement ? "File:Authorization:Retirement:ClientId" : "File:Authorization:IndexClientId"];
                if (!_uploads.NewFilesOnly || string.IsNullOrWhiteSpace(clientId) ||
                    retirement && clientId == _configuration["File:Authorization:IndexClientId"] ||
                    identity.GetProperty("clientId").GetString() != clientId ||
                    !identity.GetProperty("machineId").TryGetGuid(out var machine) || machine == Guid.Empty)
                {
                    context.Result = new StatusCodeResult(403);
                    return;
                }
                var operation = "File.Eligibility.Index";
                if (indexRead)
                {
                    operation = actionDescriptor!.MethodInfo.Name switch
                    {
                        nameof(FileReads.RetirementController.RetirementAsync) => "FileRead.Retirement",
                        nameof(FileReads.IndexScopeController.MembersAsync) => "FileRead.Members",
                        nameof(FileReads.IndexScopeController.RevisionAsync) => "FileRead.Revision",
                        nameof(FileReads.IndexReadController.MetadataAsync) => "FileRead.IndexMetadata",
                        nameof(FileReads.IndexReadController.StreamAsync) => "FileRead.IndexContent",
                        _ => throw new InvalidOperationException()
                    };
                }
                FileEntry.Bind(http, machine, operation);
                http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AbpClaimTypes.UserId,
                    machine.ToString())], "Bearer"));
                return;
            }
            if (identity.ValueKind != JsonValueKind.Object || !identity.TryGetProperty("sub", out var sub) ||
                sub.ValueKind != JsonValueKind.String || !sub.TryGetGuid(out var id) || id == Guid.Empty)
            {
                context.Result = new UnauthorizedResult();
                return;
            }
            var markers = identity.GetProperty("permissions").EnumerateArray().Select(p => p.GetString())
                .Where(p => p?.StartsWith("File.Cutover.", StringComparison.Ordinal) == true).ToArray();
            var revision = _configuration["File:Authorization:Revision"];
            var transfer = markers.Length == 1 && markers[0] == $"File.Cutover.Transfer.{revision}";
            if (_uploads.NewFilesOnly
                ? markers.Length != 1 || string.IsNullOrWhiteSpace(revision) ||
                  !transfer && markers[0] != $"File.Cutover.Workbench.{revision}"
                : markers.Length != 0)
            {
                context.Result = Unavailable();
                return;
            }
            if (context.ActionDescriptor is ControllerActionDescriptor endpoint &&
                endpoint.ControllerTypeInfo.AsType() == typeof(Tasks.FileTaskController) &&
                endpoint.MethodInfo.Name == nameof(Tasks.FileTaskController.BatchAsync) &&
                _configuration.GetSection("File:Authorization").Exists())
            {
                var match = await FileBatchRequest.MatchAsync(http);
                if (match != 200)
                {
                    context.Result = new StatusCodeResult(match);
                    return;
                }
            }
            if (context.ActionDescriptor is ControllerActionDescriptor grants &&
                grants.ControllerTypeInfo.AsType() == typeof(VersionGrants.VersionGrantController))
            {
                if (!_uploads.NewFilesOnly || !transfer)
                {
                    context.Result = new StatusCodeResult(403);
                    return;
                }
                FileEntry.Bind(http, id, VersionGrantRequest.Operation(grants.MethodInfo.Name));
            }
            else if (_uploads.NewFilesOnly)
            {
                var status = context.ActionDescriptor is ControllerActionDescriptor descriptor
                    ? await FileEntry.CheckAsync(http, descriptor, id, token.Parameter, _clients, _configuration, _readers, transfer) : 403;
                if (status != 200)
                {
                    context.Result = status == 503 ? Unavailable() : new StatusCodeResult(status);
                    return;
                }
            }
            else if (context.ActionDescriptor is ControllerActionDescriptor list &&
                list.ControllerTypeInfo.AsType() == typeof(Tasks.FileTaskController) &&
                list.MethodInfo.Name == nameof(Tasks.FileTaskController.GetListAsync))
            {
                // Both the trusted startup snapshot and the current session predate cutover.
                FileEntry.Bind(http, id, IFileEntry.LegacyTaskList);
            }
            http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AbpClaimTypes.UserId, id.ToString()), FileAccessGrant.Verified(id)], "Bearer"));
        }
        catch (Exception error) when (!ct.IsCancellationRequested &&
            error is HttpRequestException or JsonException or OperationCanceledException or InvalidOperationException or KeyNotFoundException)
        {
            context.Result = Unavailable();
        }
    }
}
