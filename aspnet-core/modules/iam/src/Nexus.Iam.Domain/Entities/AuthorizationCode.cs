using Volo.Abp.Domain.Entities;

namespace Nexus.Iam.Entities;

public class AuthorizationCode : Entity<Guid>
{
    public string CodeHash { get; set; } = string.Empty;

    public string ClientId { get; set; } = string.Empty;

    public Guid UserId { get; set; }

    public Guid SessionId { get; set; }

    public string RedirectUri { get; set; } = string.Empty;

    public string CodeChallenge { get; set; } = string.Empty;

    public string CodeChallengeMethod { get; set; } = string.Empty;

    public string Scope { get; set; } = string.Empty;

    public string? Nonce { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime? ConsumedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    protected AuthorizationCode()
    {
    }

    public AuthorizationCode(
        Guid id,
        string codeHash,
        string clientId,
        Guid userId,
        Guid sessionId,
        string redirectUri,
        string codeChallenge,
        string codeChallengeMethod,
        string scope,
        string? nonce,
        DateTime expiresAt,
        DateTime? consumedAt = null,
        DateTime? createdAt = null)
        : base(id)
    {
        CodeHash = codeHash;
        ClientId = clientId;
        UserId = userId;
        SessionId = sessionId;
        RedirectUri = redirectUri;
        CodeChallenge = codeChallenge;
        CodeChallengeMethod = codeChallengeMethod;
        Scope = scope;
        Nonce = nonce;
        ExpiresAt = expiresAt;
        ConsumedAt = consumedAt;
        CreatedAt = createdAt ?? DateTime.UtcNow;
    }

    public bool IsUsable(DateTime utcNow)
    {
        return ConsumedAt == null && ExpiresAt > utcNow;
    }

    public void MarkConsumed(DateTime utcNow)
    {
        ConsumedAt ??= utcNow;
    }
}
