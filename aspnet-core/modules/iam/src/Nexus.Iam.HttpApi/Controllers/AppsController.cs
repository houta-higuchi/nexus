using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nexus.Iam.Apps;
using Nexus.Iam.HttpApi.Common;
using Nexus.Iam.Security;

namespace Nexus.Iam.Controllers;

[Route("api/apps")]
[Authorize(AuthenticationSchemes = IamBearerAuthenticationDefaults.SchemeName)]
public class AppsController : ControllerBase
{
    private readonly IAppManagementService _appManagementService;

    public AppsController(IAppManagementService appManagementService)
    {
        _appManagementService = appManagementService;
    }

    [HttpGet]
    public async Task<IActionResult> GetList(
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromQuery] string? keyword,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return ValidationErrorFromModelState();
        }

        var outcome = await _appManagementService.GetListAsync(
            page,
            pageSize,
            keyword,
            cancellationToken);

        switch (outcome.Status)
        {
            case AppOperationStatus.Success:
                if (outcome.Data is null)
                {
                    return IamApiResults.InternalError("应用列表处理失败。");
                }

                return IamApiResults.Ok(outcome.Data);

            case AppOperationStatus.ValidationFailed:
                return IamApiResults.ValidationError(
                    outcome.Message,
                    ToErrorsDictionary(outcome.Errors));

            default:
                return IamApiResults.InternalError(
                    string.IsNullOrWhiteSpace(outcome.Message)
                        ? "应用列表处理失败。"
                        : outcome.Message);
        }
    }

    [HttpPost]
    public async Task<IActionResult> Create(
        [FromBody] CreateAppRequest? request,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return ValidationErrorFromModelState();
        }

        var outcome = await _appManagementService.CreateAsync(request, cancellationToken);
        return ToAppActionResult(outcome);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(
        Guid id,
        CancellationToken cancellationToken)
    {
        var outcome = await _appManagementService.GetAsync(id, cancellationToken);
        return ToAppActionResult(outcome);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateAppRequest? request,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return ValidationErrorFromModelState();
        }

        var outcome = await _appManagementService.UpdateAsync(
            id,
            request,
            cancellationToken);
        return ToAppActionResult(outcome);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(
        Guid id,
        CancellationToken cancellationToken)
    {
        var outcome = await _appManagementService.DeleteAsync(id, cancellationToken);
        return ToOperationActionResult(outcome);
    }

    private IActionResult ToAppActionResult(AppOutcome outcome)
    {
        switch (outcome.Status)
        {
            case AppOperationStatus.Success:
                if (outcome.App is null)
                {
                    return IamApiResults.InternalError("应用处理失败。");
                }

                return IamApiResults.Ok(outcome.App);

            case AppOperationStatus.ValidationFailed:
                return IamApiResults.ValidationError(
                    outcome.Message,
                    ToErrorsDictionary(outcome.Errors));

            case AppOperationStatus.NotFound:
                return IamApiResults.NotFound(outcome.Message);

            case AppOperationStatus.Conflict:
                return IamApiResults.Conflict(outcome.Message);

            default:
                return IamApiResults.InternalError(
                    string.IsNullOrWhiteSpace(outcome.Message)
                        ? "应用处理失败。"
                        : outcome.Message);
        }
    }

    private IActionResult ToOperationActionResult(AppOutcome outcome)
    {
        switch (outcome.Status)
        {
            case AppOperationStatus.Success:
                return IamApiResults.Ok();

            case AppOperationStatus.ValidationFailed:
                return IamApiResults.ValidationError(
                    outcome.Message,
                    ToErrorsDictionary(outcome.Errors));

            case AppOperationStatus.NotFound:
                return IamApiResults.NotFound(outcome.Message);

            case AppOperationStatus.Conflict:
                return IamApiResults.Conflict(outcome.Message);

            default:
                return IamApiResults.InternalError(
                    string.IsNullOrWhiteSpace(outcome.Message)
                        ? "应用处理失败。"
                        : outcome.Message);
        }
    }

    private IActionResult ValidationErrorFromModelState()
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var entry in ModelState)
        {
            if (entry.Value is null || entry.Value.Errors.Count == 0)
            {
                continue;
            }

            var field = NormalizeModelStateKey(entry.Key);
            var messages = entry.Value.Errors
                .Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage)
                    ? "参数非法。"
                    : error.ErrorMessage)
                .ToArray();
            errors[field] = messages;
        }

        if (errors.Count == 0)
        {
            errors["request"] = new[] { "请求参数非法。" };
        }

        return IamApiResults.ValidationError("请求参数非法。", errors);
    }

    private static string NormalizeModelStateKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return "request";
        }

        var normalized = key.TrimStart('$', '.');
        return string.IsNullOrWhiteSpace(normalized) ? "request" : normalized;
    }

    private static IDictionary<string, string[]>? ToErrorsDictionary(
        IReadOnlyDictionary<string, string[]>? errors)
    {
        return errors?.ToDictionary(
            pair => pair.Key,
            pair => pair.Value,
            StringComparer.Ordinal);
    }
}
