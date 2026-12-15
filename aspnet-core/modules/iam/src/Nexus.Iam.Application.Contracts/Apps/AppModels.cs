using System.Text.Json.Serialization;

namespace Nexus.Iam.Apps;

public class AppDto
{
    [JsonPropertyName("id")]
    public Guid Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("code")]
    public string Code { get; set; } = string.Empty;

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("createdAt")]
    public DateTime CreatedAt { get; set; }

    [JsonPropertyName("updatedAt")]
    public DateTime UpdatedAt { get; set; }
}

public class AppListResult
{
    [JsonPropertyName("items")]
    public IReadOnlyList<AppDto> Items { get; set; } = Array.Empty<AppDto>();

    [JsonPropertyName("total")]
    public int Total { get; set; }

    [JsonPropertyName("page")]
    public int Page { get; set; }

    [JsonPropertyName("pageSize")]
    public int PageSize { get; set; }
}

public class CreateAppRequest
{
    public string? Name { get; set; }

    public string? Code { get; set; }

    public string? Url { get; set; }

    public string? Description { get; set; }
}

public class UpdateAppRequest
{
    public string? Name { get; set; }

    public string? Code { get; set; }

    public string? Url { get; set; }

    public string? Description { get; set; }
}

public enum AppOperationStatus
{
    Success,
    ValidationFailed,
    NotFound,
    Conflict
}

public sealed class AppOutcome
{
    public AppOperationStatus Status { get; init; }

    public string Message { get; init; } = string.Empty;

    public AppDto? App { get; init; }

    public IReadOnlyDictionary<string, string[]>? Errors { get; init; }

    public static AppOutcome Success(AppDto? app = null)
    {
        return new AppOutcome
        {
            Status = AppOperationStatus.Success,
            Message = "ok",
            App = app
        };
    }

    public static AppOutcome ValidationFailed(
        IReadOnlyDictionary<string, string[]> errors,
        string message = "请求参数非法。")
    {
        return new AppOutcome
        {
            Status = AppOperationStatus.ValidationFailed,
            Message = message,
            Errors = errors
        };
    }

    public static AppOutcome NotFound(string message = "应用不存在。")
    {
        return new AppOutcome
        {
            Status = AppOperationStatus.NotFound,
            Message = message
        };
    }

    public static AppOutcome Conflict(string message = "应用编码已存在。")
    {
        return new AppOutcome
        {
            Status = AppOperationStatus.Conflict,
            Message = message
        };
    }
}

public sealed class AppListOutcome
{
    public AppOperationStatus Status { get; init; }

    public string Message { get; init; } = string.Empty;

    public AppListResult? Data { get; init; }

    public IReadOnlyDictionary<string, string[]>? Errors { get; init; }

    public static AppListOutcome Success(AppListResult data)
    {
        return new AppListOutcome
        {
            Status = AppOperationStatus.Success,
            Message = "ok",
            Data = data
        };
    }

    public static AppListOutcome ValidationFailed(
        IReadOnlyDictionary<string, string[]> errors,
        string message = "请求参数非法。")
    {
        return new AppListOutcome
        {
            Status = AppOperationStatus.ValidationFailed,
            Message = message,
            Errors = errors
        };
    }
}
