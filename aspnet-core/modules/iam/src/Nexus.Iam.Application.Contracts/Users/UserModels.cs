using System.Text.Json.Serialization;

namespace Nexus.Iam.Users;

public class UserDto
{
    [JsonPropertyName("id")]
    public Guid Id { get; set; }

    [JsonPropertyName("username")]
    public string Username { get; set; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = string.Empty;

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; }

    [JsonPropertyName("createdAt")]
    public DateTime CreatedAt { get; set; }

    [JsonPropertyName("updatedAt")]
    public DateTime UpdatedAt { get; set; }
}

public class UserListResult
{
    [JsonPropertyName("items")]
    public IReadOnlyList<UserDto> Items { get; set; } = Array.Empty<UserDto>();

    [JsonPropertyName("total")]
    public int Total { get; set; }

    [JsonPropertyName("page")]
    public int Page { get; set; }

    [JsonPropertyName("pageSize")]
    public int PageSize { get; set; }
}

public class CreateUserRequest
{
    public string? Username { get; set; }

    public string? DisplayName { get; set; }

    public string? Password { get; set; }

    public bool? Enabled { get; set; }
}

public class UpdateUserRequest
{
    public string? DisplayName { get; set; }

    public bool? Enabled { get; set; }
}

public class ResetPasswordRequest
{
    public string? NewPassword { get; set; }
}

public enum UserOperationStatus
{
    Success,
    ValidationFailed,
    NotFound,
    Conflict
}

public sealed class UserOutcome
{
    public UserOperationStatus Status { get; init; }

    public string Message { get; init; } = string.Empty;

    public UserDto? User { get; init; }

    public IReadOnlyDictionary<string, string[]>? Errors { get; init; }

    public static UserOutcome Success(UserDto? user = null)
    {
        return new UserOutcome
        {
            Status = UserOperationStatus.Success,
            Message = "ok",
            User = user
        };
    }

    public static UserOutcome ValidationFailed(
        IReadOnlyDictionary<string, string[]> errors,
        string message = "请求参数非法。")
    {
        return new UserOutcome
        {
            Status = UserOperationStatus.ValidationFailed,
            Message = message,
            Errors = errors
        };
    }

    public static UserOutcome NotFound(string message = "用户不存在。")
    {
        return new UserOutcome
        {
            Status = UserOperationStatus.NotFound,
            Message = message
        };
    }

    public static UserOutcome Conflict(string message = "用户名已存在。")
    {
        return new UserOutcome
        {
            Status = UserOperationStatus.Conflict,
            Message = message
        };
    }
}

public sealed class UserListOutcome
{
    public UserOperationStatus Status { get; init; }

    public string Message { get; init; } = string.Empty;

    public UserListResult? Data { get; init; }

    public IReadOnlyDictionary<string, string[]>? Errors { get; init; }

    public static UserListOutcome Success(UserListResult data)
    {
        return new UserListOutcome
        {
            Status = UserOperationStatus.Success,
            Message = "ok",
            Data = data
        };
    }

    public static UserListOutcome ValidationFailed(
        IReadOnlyDictionary<string, string[]> errors,
        string message = "请求参数非法。")
    {
        return new UserListOutcome
        {
            Status = UserOperationStatus.ValidationFailed,
            Message = message,
            Errors = errors
        };
    }
}
