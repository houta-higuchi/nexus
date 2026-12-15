using System.Text;
using Nexus.Iam.Security;

namespace Nexus.Iam.Configuration;

/// <summary>
/// Startup validation for the IAM configuration. Error messages never contain
/// secret values such as signing keys.
/// </summary>
public static class IamOptionsValidator
{
    /// <summary>
    /// Development-only default signing key shipped in appsettings.Development.json.
    /// It is rejected outside the Development environment.
    /// </summary>
    public const string DevelopmentDefaultSigningKey =
        "nexus-iam-dev-only-signing-key-please-change-in-production";

    public const int MinimumSigningKeyBytes = 32;

    public static ValidationResult Validate(IamOptions? options, string? environmentName)
    {
        var errors = new List<ValidationError>();

        if (options is null)
        {
            return ValidationResult.Fail("IAM options are missing.");
        }

        var isDevelopment = string.Equals(
            environmentName,
            "Development",
            StringComparison.OrdinalIgnoreCase);

        ValidateDatabase(options.Database, errors);
        ValidateAuth(options.Auth, errors);
        ValidateJwt(options.Jwt, isDevelopment, errors);
        errors.AddRange(OAuthOptionsValidator.Validate(options.OAuth).Errors);

        return errors.Count == 0
            ? ValidationResult.Success
            : new ValidationResult(errors);
    }

    private static void ValidateDatabase(DatabaseOptions? database, List<ValidationError> errors)
    {
        if (database is null || string.IsNullOrWhiteSpace(database.Path))
        {
            errors.Add(new ValidationError("Iam:Database:Path must not be empty."));
        }
    }

    private static void ValidateAuth(AuthOptions? auth, List<ValidationError> errors)
    {
        if (auth is null)
        {
            errors.Add(new ValidationError("Iam:Auth configuration is missing."));
            return;
        }

        if (auth.SessionLifetimeMinutes <= 0)
        {
            errors.Add(new ValidationError("Iam:Auth:SessionLifetimeMinutes must be positive."));
        }

        if (auth.AccessTokenLifetimeMinutes <= 0)
        {
            errors.Add(new ValidationError("Iam:Auth:AccessTokenLifetimeMinutes must be positive."));
        }

        if (auth.AuthorizationCodeLifetimeSeconds <= 0)
        {
            errors.Add(new ValidationError("Iam:Auth:AuthorizationCodeLifetimeSeconds must be positive."));
        }

        if (string.IsNullOrWhiteSpace(auth.CookieName))
        {
            errors.Add(new ValidationError("Iam:Auth:CookieName must not be empty."));
        }
    }

    private static void ValidateJwt(JwtOptions? jwt, bool isDevelopment, List<ValidationError> errors)
    {
        if (jwt is null)
        {
            errors.Add(new ValidationError("Iam:Jwt configuration is missing."));
            return;
        }

        var signingKey = jwt.SigningKey;
        if (string.IsNullOrWhiteSpace(signingKey))
        {
            errors.Add(new ValidationError("Iam:Jwt:SigningKey must be configured."));
        }
        else
        {
            var byteCount = Encoding.UTF8.GetByteCount(signingKey);
            if (byteCount < MinimumSigningKeyBytes)
            {
                errors.Add(new ValidationError(
                    $"Iam:Jwt:SigningKey must be at least {MinimumSigningKeyBytes} UTF-8 bytes."));
            }

            if (!isDevelopment && string.Equals(
                    signingKey,
                    DevelopmentDefaultSigningKey,
                    StringComparison.Ordinal))
            {
                errors.Add(new ValidationError(
                    "Iam:Jwt:SigningKey must not use the development default outside Development."));
            }
        }

        if (jwt.ClockSkewSeconds < 0)
        {
            errors.Add(new ValidationError("Iam:Jwt:ClockSkewSeconds must be zero or positive."));
        }
    }
}
