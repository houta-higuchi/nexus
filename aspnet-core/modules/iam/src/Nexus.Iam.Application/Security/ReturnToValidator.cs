namespace Nexus.Iam.Security;

public static class ReturnToValidator
{
    private const string AuthorizePath = "/api/oauth/authorize";

    public static ValidationResult Validate(string? returnTo, string? issuer)
    {
        if (string.IsNullOrWhiteSpace(returnTo))
        {
            return ValidationResult.Fail("returnTo 不能为空。");
        }

        if (string.IsNullOrWhiteSpace(issuer))
        {
            return ValidationResult.Fail("服务端 Issuer 配置无效。");
        }

        if (!Uri.TryCreate(issuer, UriKind.Absolute, out var issuerUri)
            || !IsHttpUri(issuerUri))
        {
            return ValidationResult.Fail("服务端 Issuer 配置无效。");
        }

        if (!Uri.TryCreate(returnTo, UriKind.Absolute, out var returnUri)
            || !IsHttpUri(returnUri))
        {
            return ValidationResult.Fail("returnTo 须为合法的绝对 http/https URL。");
        }

        if (!string.IsNullOrEmpty(returnUri.UserInfo)
            || !string.IsNullOrEmpty(returnUri.Fragment))
        {
            return ValidationResult.Fail("returnTo 不允许包含用户信息或片段。");
        }

        if (!string.Equals(returnUri.Scheme, issuerUri.Scheme, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(returnUri.Host, issuerUri.Host, StringComparison.OrdinalIgnoreCase)
            || returnUri.Port != issuerUri.Port)
        {
            return ValidationResult.Fail("returnTo 必须属于配置的 Issuer 源。");
        }

        if (!string.Equals(returnUri.AbsolutePath, AuthorizePath, StringComparison.Ordinal))
        {
            return ValidationResult.Fail("returnTo 路径必须为 /api/oauth/authorize。");
        }

        return ValidationResult.Success;
    }

    private static bool IsHttpUri(Uri uri)
    {
        return string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            || string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
    }
}
