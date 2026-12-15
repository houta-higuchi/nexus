using System.Text.Json.Serialization;

namespace Nexus.Iam.Common;

public class ApiResponse
{
    [JsonPropertyName("code")]
    public int Code { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = "ok";

    [JsonPropertyName("data")]
    public object? Data { get; set; }

    [JsonPropertyName("errors")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IDictionary<string, string[]>? Errors { get; set; }

    public static ApiResponse Ok(object? data = null, string message = "ok")
    {
        return new ApiResponse
        {
            Code = IamErrorCodes.Success,
            Message = message,
            Data = data
        };
    }

    public static ApiResponse Fail(
        int code,
        string message,
        IDictionary<string, string[]>? errors = null)
    {
        return new ApiResponse
        {
            Code = code,
            Message = message,
            Errors = errors
        };
    }
}

public class ApiResponse<T>
{
    [JsonPropertyName("code")]
    public int Code { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = "ok";

    [JsonPropertyName("data")]
    public T? Data { get; set; }

    [JsonPropertyName("errors")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IDictionary<string, string[]>? Errors { get; set; }

    public static ApiResponse<T> Ok(T data, string message = "ok")
    {
        return new ApiResponse<T>
        {
            Code = IamErrorCodes.Success,
            Message = message,
            Data = data
        };
    }

    public static ApiResponse<T> Fail(
        int code,
        string message,
        IDictionary<string, string[]>? errors = null)
    {
        return new ApiResponse<T>
        {
            Code = code,
            Message = message,
            Errors = errors
        };
    }
}
