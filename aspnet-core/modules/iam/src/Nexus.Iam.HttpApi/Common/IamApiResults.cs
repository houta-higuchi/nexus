using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Nexus.Iam.Common;

namespace Nexus.Iam.HttpApi.Common;

public static class IamApiResults
{
    public static ObjectResult Ok(object? data = null, string message = "ok")
    {
        return new ObjectResult(ApiResponse.Ok(data, message))
        {
            StatusCode = StatusCodes.Status200OK
        };
    }

    public static ObjectResult ValidationError(
        string message,
        IDictionary<string, string[]>? errors = null)
    {
        return new ObjectResult(ApiResponse.Fail(IamErrorCodes.ValidationError, message, errors))
        {
            StatusCode = StatusCodes.Status400BadRequest
        };
    }

    public static ObjectResult Unauthorized(string message)
    {
        return new ObjectResult(ApiResponse.Fail(IamErrorCodes.Unauthorized, message))
        {
            StatusCode = StatusCodes.Status401Unauthorized
        };
    }

    public static ObjectResult NotFound(string message)
    {
        return new ObjectResult(ApiResponse.Fail(IamErrorCodes.NotFound, message))
        {
            StatusCode = StatusCodes.Status404NotFound
        };
    }

    public static ObjectResult Conflict(string message)
    {
        return new ObjectResult(ApiResponse.Fail(IamErrorCodes.Conflict, message))
        {
            StatusCode = StatusCodes.Status409Conflict
        };
    }

    public static ObjectResult InternalError(string message)
    {
        return new ObjectResult(ApiResponse.Fail(IamErrorCodes.InternalError, message))
        {
            StatusCode = StatusCodes.Status500InternalServerError
        };
    }

    public static ObjectResult OAuthError(
        string error,
        string errorDescription,
        int statusCode = StatusCodes.Status400BadRequest)
    {
        return new ObjectResult(OAuthErrorResponse.Create(error, errorDescription))
        {
            StatusCode = statusCode
        };
    }

    public static ObjectResult FromStatus(
        int httpStatusCode,
        string message,
        IDictionary<string, string[]>? errors = null)
    {
        return new ObjectResult(
            ApiResponse.Fail(IamErrorCodes.FromHttpStatusCode(httpStatusCode), message, errors))
        {
            StatusCode = httpStatusCode
        };
    }
}
