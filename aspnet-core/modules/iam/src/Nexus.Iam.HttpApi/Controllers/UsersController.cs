using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nexus.Iam.HttpApi.Common;
using Nexus.Iam.Security;
using Nexus.Iam.Users;

namespace Nexus.Iam.Controllers;

[Route("api/users")]
[Authorize(AuthenticationSchemes = IamBearerAuthenticationDefaults.SchemeName)]
public class UsersController : ControllerBase
{
    private readonly IUserManagementService _userManagementService;

    public UsersController(IUserManagementService userManagementService)
    {
        _userManagementService = userManagementService;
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

        var outcome = await _userManagementService.GetListAsync(
            page,
            pageSize,
            keyword,
            cancellationToken);

        switch (outcome.Status)
        {
            case UserOperationStatus.Success:
                if (outcome.Data is null)
                {
                    return IamApiResults.InternalError("用户列表处理失败。");
                }

                return IamApiResults.Ok(outcome.Data);

            case UserOperationStatus.ValidationFailed:
                return IamApiResults.ValidationError(
                    outcome.Message,
                    ToErrorsDictionary(outcome.Errors));

            default:
                return IamApiResults.InternalError(
                    string.IsNullOrWhiteSpace(outcome.Message)
                        ? "用户列表处理失败。"
                        : outcome.Message);
        }
    }

    [HttpPost]
    public async Task<IActionResult> Create(
        [FromBody] CreateUserRequest? request,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return ValidationErrorFromModelState();
        }

        var outcome = await _userManagementService.CreateAsync(request, cancellationToken);
        return ToUserActionResult(outcome);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(
        Guid id,
        CancellationToken cancellationToken)
    {
        var outcome = await _userManagementService.GetAsync(id, cancellationToken);
        return ToUserActionResult(outcome);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateUserRequest? request,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return ValidationErrorFromModelState();
        }

        var outcome = await _userManagementService.UpdateAsync(
            id,
            request,
            cancellationToken);
        return ToUserActionResult(outcome);
    }

    [HttpPost("{id:guid}/password")]
    public async Task<IActionResult> ResetPassword(
        Guid id,
        [FromBody] ResetPasswordRequest? request,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return ValidationErrorFromModelState();
        }

        var outcome = await _userManagementService.ResetPasswordAsync(
            id,
            request,
            cancellationToken);
        return ToOperationActionResult(outcome);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(
        Guid id,
        CancellationToken cancellationToken)
    {
        var outcome = await _userManagementService.DeleteAsync(id, cancellationToken);
        return ToOperationActionResult(outcome);
    }

    private IActionResult ToUserActionResult(UserOutcome outcome)
    {
        switch (outcome.Status)
        {
            case UserOperationStatus.Success:
                if (outcome.User is null)
                {
                    return IamApiResults.InternalError("用户处理失败。");
                }

                return IamApiResults.Ok(outcome.User);

            case UserOperationStatus.ValidationFailed:
                return IamApiResults.ValidationError(
                    outcome.Message,
                    ToErrorsDictionary(outcome.Errors));

            case UserOperationStatus.NotFound:
                return IamApiResults.NotFound(outcome.Message);

            case UserOperationStatus.Conflict:
                return IamApiResults.Conflict(outcome.Message);

            default:
                return IamApiResults.InternalError(
                    string.IsNullOrWhiteSpace(outcome.Message)
                        ? "用户处理失败。"
                        : outcome.Message);
        }
    }

    private IActionResult ToOperationActionResult(UserOutcome outcome)
    {
        switch (outcome.Status)
        {
            case UserOperationStatus.Success:
                return IamApiResults.Ok();

            case UserOperationStatus.ValidationFailed:
                return IamApiResults.ValidationError(
                    outcome.Message,
                    ToErrorsDictionary(outcome.Errors));

            case UserOperationStatus.NotFound:
                return IamApiResults.NotFound(outcome.Message);

            case UserOperationStatus.Conflict:
                return IamApiResults.Conflict(outcome.Message);

            default:
                return IamApiResults.InternalError(
                    string.IsNullOrWhiteSpace(outcome.Message)
                        ? "用户处理失败。"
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
