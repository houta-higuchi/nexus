namespace Nexus.Iam.Security;

public static class RedirectUriValidator
{
    public static ValidationResult Validate(
        string? redirectUri,
        IEnumerable<string>? whitelist)
    {
        if (string.IsNullOrWhiteSpace(redirectUri))
        {
            return ValidationResult.Fail("redirect_uri 不能为空。");
        }

        if (whitelist is null)
        {
            return ValidationResult.Fail("redirect_uri 不在白名单中。");
        }

        if (!IsValidAbsoluteHttpUri(redirectUri))
        {
            return ValidationResult.Fail("redirect_uri 须为合法的绝对 http/https URL。");
        }

        foreach (var allowed in whitelist)
        {
            if (string.Equals(allowed, redirectUri, StringComparison.Ordinal))
            {
                return ValidationResult.Success;
            }
        }

        return ValidationResult.Fail("redirect_uri 不在白名单中。");
    }

    internal static bool IsValidAbsoluteHttpUri(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(uri.Fragment))
        {
            return false;
        }

        return true;
    }
}
