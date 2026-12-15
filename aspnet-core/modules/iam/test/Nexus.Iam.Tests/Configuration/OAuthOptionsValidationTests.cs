using Nexus.Iam.Configuration;
using Nexus.Iam.Security;
using Xunit;

namespace Nexus.Iam.Tests.Configuration;

public class OAuthOptionsValidationTests
{
    private const string DevDefaultSigningKey =
        "nexus-iam-dev-only-signing-key-please-change-in-production";

    [Fact]
    public void OAuthOptionsValidator_ValidatesClientsWhitelistAndDevDefaults()
    {
        var valid = CreateValidOAuthOptions();
        Assert.True(OAuthOptionsValidator.Validate(valid).IsValid);

        var emptyClients = CreateValidOAuthOptions();
        emptyClients.Clients.Clear();
        Assert.False(OAuthOptionsValidator.Validate(emptyClients).IsValid);

        var duplicateClients = CreateValidOAuthOptions();
        duplicateClients.Clients.Add(new OAuthClientOptions
        {
            ClientId = "iam-admin",
            Name = "重复客户端"
        });
        Assert.False(OAuthOptionsValidator.Validate(duplicateClients).IsValid);

        var blankClient = CreateValidOAuthOptions();
        blankClient.Clients[0].ClientId = "  ";
        Assert.False(OAuthOptionsValidator.Validate(blankClient).IsValid);

        var unknownWhitelistKey = CreateValidOAuthOptions();
        unknownWhitelistKey.RedirectWhitelist["ghost-client"] = new List<string>
        {
            "http://localhost:9999/callback"
        };
        Assert.False(OAuthOptionsValidator.Validate(unknownWhitelistKey).IsValid);

        var relativeUri = CreateValidOAuthOptions();
        relativeUri.RedirectWhitelist["iam-admin"] = new List<string> { "/callback" };
        Assert.False(OAuthOptionsValidator.Validate(relativeUri).IsValid);

        var nonHttpScheme = CreateValidOAuthOptions();
        nonHttpScheme.RedirectWhitelist["iam-admin"] = new List<string>
        {
            "ftp://localhost:5666/callback"
        };
        Assert.False(OAuthOptionsValidator.Validate(nonHttpScheme).IsValid);

        var userinfoUri = CreateValidOAuthOptions();
        userinfoUri.RedirectWhitelist["iam-admin"] = new List<string>
        {
            "http://user:supersecret@localhost:5666/"
        };
        var userinfoResult = OAuthOptionsValidator.Validate(userinfoUri);
        Assert.False(userinfoResult.IsValid);
        Assert.DoesNotContain(
            "supersecret",
            string.Join("; ", userinfoResult.Errors.Select(error => error.Message)),
            StringComparison.Ordinal);

        var fragmentUri = CreateValidOAuthOptions();
        fragmentUri.RedirectWhitelist["iam-admin"] = new List<string>
        {
            "http://localhost:5666/#frag"
        };
        Assert.False(OAuthOptionsValidator.Validate(fragmentUri).IsValid);

        var duplicateUri = CreateValidOAuthOptions();
        duplicateUri.RedirectWhitelist["iam-admin"] = new List<string>
        {
            "http://localhost:5666/",
            "http://localhost:5666/"
        };
        Assert.False(OAuthOptionsValidator.Validate(duplicateUri).IsValid);

        // Non-Development must reject the development default signing key.
        var fullOptions = CreateValidIamOptions();
        fullOptions.Jwt.SigningKey = DevDefaultSigningKey;
        Assert.True(IamOptionsValidator.Validate(fullOptions, "Development").IsValid);

        var productionResult = IamOptionsValidator.Validate(fullOptions, "Production");
        Assert.False(productionResult.IsValid);
        Assert.DoesNotContain(
            DevDefaultSigningKey,
            string.Join("; ", productionResult.Errors.Select(error => error.Message)),
            StringComparison.Ordinal);
    }

    private static OAuthOptions CreateValidOAuthOptions()
    {
        return new OAuthOptions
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
        };
    }

    private static IamOptions CreateValidIamOptions()
    {
        return new IamOptions
        {
            Database = new DatabaseOptions { Path = "data/test-nexus-iam.db" },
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
            OAuth = CreateValidOAuthOptions(),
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
                        Url = "http://localhost:5666/"
                    }
                }
            }
        };
    }
}
