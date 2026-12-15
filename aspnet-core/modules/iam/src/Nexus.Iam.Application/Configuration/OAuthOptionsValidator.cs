using Nexus.Iam.Security;

namespace Nexus.Iam.Configuration;

/// <summary>
/// Validates registered OAuth clients and their exact redirect URI whitelist.
/// Error messages never echo raw configuration values that may contain secrets.
/// </summary>
public static class OAuthOptionsValidator
{
    public static ValidationResult Validate(OAuthOptions? options)
    {
        var errors = new List<ValidationError>();

        if (options is null)
        {
            return ValidationResult.Fail("Iam:OAuth configuration is missing.");
        }

        ValidateEndpointUrl(options.Issuer, "Iam:OAuth:Issuer", errors);
        ValidateEndpointUrl(options.SsoLoginUrl, "Iam:OAuth:SsoLoginUrl", errors);

        var clientIds = new HashSet<string>(StringComparer.Ordinal);
        if (options.Clients is null || options.Clients.Count == 0)
        {
            errors.Add(new ValidationError("Iam:OAuth:Clients must contain at least one client."));
        }
        else
        {
            for (var index = 0; index < options.Clients.Count; index++)
            {
                var client = options.Clients[index];
                if (client is null || string.IsNullOrWhiteSpace(client.ClientId))
                {
                    errors.Add(new ValidationError(
                        $"Iam:OAuth:Clients[{index}]:ClientId must not be empty."));
                    continue;
                }

                if (!clientIds.Add(client.ClientId))
                {
                    errors.Add(new ValidationError(
                        $"Iam:OAuth:Clients contains a duplicate ClientId '{client.ClientId}'."));
                }
            }
        }

        if (options.RedirectWhitelist is null)
        {
            errors.Add(new ValidationError("Iam:OAuth:RedirectWhitelist is missing."));
            return Build(errors);
        }

        foreach (var pair in options.RedirectWhitelist)
        {
            if (string.IsNullOrWhiteSpace(pair.Key))
            {
                errors.Add(new ValidationError(
                    "Iam:OAuth:RedirectWhitelist contains an empty client key."));
                continue;
            }

            if (!clientIds.Contains(pair.Key))
            {
                errors.Add(new ValidationError(
                    $"Iam:OAuth:RedirectWhitelist references unregistered client '{pair.Key}'."));
            }

            if (pair.Value is null)
            {
                errors.Add(new ValidationError(
                    $"Iam:OAuth:RedirectWhitelist for client '{pair.Key}' is missing."));
                continue;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < pair.Value.Count; index++)
            {
                var uri = pair.Value[index];
                if (!IsValidRedirectUri(uri))
                {
                    errors.Add(new ValidationError(
                        $"Iam:OAuth:RedirectWhitelist for client '{pair.Key}' entry {index} "
                        + "must be an absolute http/https URI without userinfo or fragment."));
                    continue;
                }

                if (!seen.Add(uri))
                {
                    errors.Add(new ValidationError(
                        $"Iam:OAuth:RedirectWhitelist for client '{pair.Key}' contains duplicate URIs."));
                }
            }
        }

        return Build(errors);
    }

    internal static bool IsValidRedirectUri(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (value.Contains('#', StringComparison.Ordinal))
        {
            return false;
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!IsHttpScheme(uri))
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

    private static bool IsHttpScheme(Uri uri)
    {
        return string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            || string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
    }

    private static void ValidateEndpointUrl(
        string? value,
        string key,
        List<ValidationError> errors)
    {
        if (!IsValidRedirectUri(value))
        {
            errors.Add(new ValidationError(
                $"{key} must be an absolute http/https URI without userinfo or fragment."));
        }
    }

    private static ValidationResult Build(List<ValidationError> errors)
    {
        return errors.Count == 0
            ? ValidationResult.Success
            : new ValidationResult(errors);
    }
}
