namespace Nexus.Iam.Configuration;

/// <summary>
/// Bound representation of the <c>Iam</c> configuration section.
/// </summary>
public class IamOptions
{
    public DatabaseOptions Database { get; set; } = new();

    public AuthOptions Auth { get; set; } = new();

    public JwtOptions Jwt { get; set; } = new();

    public OAuthOptions OAuth { get; set; } = new();

    public SeedOptions Seed { get; set; } = new();
}

public class DatabaseOptions
{
    public string Path { get; set; } = string.Empty;
}

public class AuthOptions
{
    public int SessionLifetimeMinutes { get; set; } = 480;

    public int AccessTokenLifetimeMinutes { get; set; } = 60;

    public int AuthorizationCodeLifetimeSeconds { get; set; } = 60;

    public string CookieName { get; set; } = "nexus_iam_session";

    public bool CookieSecure { get; set; }
}

public class JwtOptions
{
    public string SigningKey { get; set; } = string.Empty;

    public int ClockSkewSeconds { get; set; }
}

public class OAuthOptions
{
    public string Issuer { get; set; } = string.Empty;

    public string SsoLoginUrl { get; set; } = string.Empty;

    public List<OAuthClientOptions> Clients { get; set; } = new();

    public Dictionary<string, List<string>> RedirectWhitelist { get; set; } = new();
}

public class OAuthClientOptions
{
    public string ClientId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
}

public class SeedOptions
{
    public InitialUserOptions InitialUser { get; set; } = new();

    public List<DefaultAppOptions> DefaultApps { get; set; } = new();
}

public class InitialUserOptions
{
    public string Username { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;
}

public class DefaultAppOptions
{
    public string Name { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;

    public string Url { get; set; } = string.Empty;

    public string? Description { get; set; }
}
