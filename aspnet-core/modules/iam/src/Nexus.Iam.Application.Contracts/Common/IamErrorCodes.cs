namespace Nexus.Iam.Common;

public static class IamErrorCodes
{
    public const int Success = 0;
    public const int ValidationError = 40001;
    public const int Unauthorized = 40101;
    public const int NotFound = 40401;
    public const int Conflict = 40901;
    public const int InternalError = 50001;

    public static int FromHttpStatusCode(int statusCode)
    {
        return statusCode switch
        {
            400 => ValidationError,
            401 => Unauthorized,
            404 => NotFound,
            409 => Conflict,
            500 => InternalError,
            _ when statusCode >= 400 && statusCode < 500 => ValidationError,
            _ => InternalError
        };
    }
}
