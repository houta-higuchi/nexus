using Nexus.Iam.Configuration;
using Nexus.Iam.Security;
using Xunit;

namespace Nexus.Iam.Tests.Configuration;

public class IamOptionsValidatorTests
{
    private const string DevDefaultSigningKey =
        "nexus-iam-dev-only-signing-key-please-change-in-production";

    [Fact]
    public void IamOptionsValidator_RejectsInvalidSigningKeyAndClockSkew()
    {
        var valid = CreateValidOptions();
        var validResult = IamOptionsValidator.Validate(valid, "Development");
        Assert.True(validResult.IsValid, Describe(validResult));

        // Development may use the documented development default signing key.
        var developmentDefaultKey = CreateValidOptions();
        developmentDefaultKey.Jwt.SigningKey = DevDefaultSigningKey;
        Assert.True(
            IamOptionsValidator.Validate(developmentDefaultKey, "Development").IsValid);

        // Non-Development must reject the development default signing key without echoing it.
        var productionDefaultKey = IamOptionsValidator.Validate(developmentDefaultKey, "Production");
        Assert.False(productionDefaultKey.IsValid);
        AssertNoSecret(productionDefaultKey, DevDefaultSigningKey);

        // Missing/blank/null signing key fails.
        var blankKey = CreateValidOptions();
        blankKey.Jwt.SigningKey = "   ";
        Assert.False(IamOptionsValidator.Validate(blankKey, "Development").IsValid);

        var emptyKey = CreateValidOptions();
        emptyKey.Jwt.SigningKey = string.Empty;
        Assert.False(IamOptionsValidator.Validate(emptyKey, "Development").IsValid);

        var nullKey = CreateValidOptions();
        nullKey.Jwt.SigningKey = null!;
        Assert.False(IamOptionsValidator.Validate(nullKey, "Development").IsValid);

        // Short signing key fails and the error message must not contain the key value.
        const string shortKey = "short-signing-key-secret-value";
        var shortKeyOptions = CreateValidOptions();
        shortKeyOptions.Jwt.SigningKey = shortKey;
        var shortKeyResult = IamOptionsValidator.Validate(shortKeyOptions, "Development");
        Assert.False(shortKeyResult.IsValid);
        AssertNoSecret(shortKeyResult, shortKey);

        // UTF-8 byte length boundary: 32 ASCII bytes is valid, 31 is not; UTF-8 byte count is used.
        var boundaryValid = CreateValidOptions();
        boundaryValid.Jwt.SigningKey = new string('k', 32);
        Assert.True(IamOptionsValidator.Validate(boundaryValid, "Development").IsValid);

        var boundaryInvalid = CreateValidOptions();
        boundaryInvalid.Jwt.SigningKey = new string('k', 31);
        Assert.False(IamOptionsValidator.Validate(boundaryInvalid, "Development").IsValid);

        var multibyteValid = CreateValidOptions();
        multibyteValid.Jwt.SigningKey = new string('签', 11); // 33 UTF-8 bytes
        Assert.True(IamOptionsValidator.Validate(multibyteValid, "Development").IsValid);

        // ClockSkewSeconds must be non-negative.
        var negativeSkew = CreateValidOptions();
        negativeSkew.Jwt.ClockSkewSeconds = -1;
        Assert.False(IamOptionsValidator.Validate(negativeSkew, "Development").IsValid);

        var zeroSkew = CreateValidOptions();
        zeroSkew.Jwt.ClockSkewSeconds = 0;
        Assert.True(IamOptionsValidator.Validate(zeroSkew, "Development").IsValid);

        var positiveSkew = CreateValidOptions();
        positiveSkew.Jwt.ClockSkewSeconds = 300;
        Assert.True(IamOptionsValidator.Validate(positiveSkew, "Development").IsValid);

        // Values applied as configuration overrides produce a valid configuration.
        var overridden = CreateValidOptions();
        overridden.Jwt.SigningKey = new string('o', 32);
        overridden.Jwt.ClockSkewSeconds = 30;
        overridden.OAuth.RedirectWhitelist["iam-admin"] = new List<string>
        {
            "http://localhost:5666/callback"
        };
        var overriddenResult = IamOptionsValidator.Validate(overridden, "Development");
        Assert.True(overriddenResult.IsValid, Describe(overriddenResult));
    }

    private static IamOptions CreateValidOptions()
    {
        return new IamOptions
        {
            Database = new DatabaseOptions
            {
                Path = "data/test-nexus-iam.db"
            },
            Auth = new AuthOptions
            {
                SessionLifetimeMinutes = 480,
                AccessTokenLifetimeMinutes = 60,
                AuthorizationCodeLifetimeSeconds = 60,
                CookieName = "nexus_iam_session",
                CookieSecure = false
            },
            Jwt = new JwtOptions
            {
                SigningKey = new string('k', 32),
                ClockSkewSeconds = 0
            },
            OAuth = new OAuthOptions
            {
                Issuer = "http://localhost:5000",
                SsoLoginUrl = "http://localhost:5668/login",
                Clients = new List<OAuthClientOptions>
                {
                    new OAuthClientOptions { ClientId = "iam-admin", Name = "IAM 管理后台" },
                    new OAuthClientOptions { ClientId = "file-admin", Name = "文件管理后台" }
                },
                RedirectWhitelist = new Dictionary<string, List<string>>
                {
                    ["iam-admin"] = new List<string> { "http://localhost:5666/" },
                    ["file-admin"] = new List<string> { "http://localhost:5667/" }
                }
            },
            Seed = new SeedOptions
            {
                InitialUser = new InitialUserOptions
                {
                    Username = "admin",
                    DisplayName = "平台管理员",
                    Password = "ValidPass123",
                    Enabled = true
                },
                DefaultApps = new List<DefaultAppOptions>
                {
                    new DefaultAppOptions
                    {
                        Name = "IAM 管理后台",
                        Code = "iam-admin",
                        Url = "http://localhost:5666/",
                        Description = "Nexus IAM 管理后台"
                    }
                }
            }
        };
    }

    private static string Describe(ValidationResult result)
    {
        return string.Join("; ", result.Errors.Select(error => error.Message));
    }

    private static void AssertNoSecret(ValidationResult result, string secret)
    {
        var text = Describe(result);
        Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
    }
}
