using Volo.Abp.Domain.Entities;

namespace Nexus.Iam.Entities;

public class SsoSession : Entity<Guid>
{
    public Guid UserId { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public DateTime ExpiresAt { get; set; }

    public DateTime? RevokedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    protected SsoSession()
    {
    }

    public SsoSession(
        Guid id,
        Guid userId,
        string tokenHash,
        DateTime expiresAt,
        DateTime? revokedAt = null,
        DateTime? createdAt = null)
        : base(id)
    {
        UserId = userId;
        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
        RevokedAt = revokedAt;
        CreatedAt = createdAt ?? DateTime.UtcNow;
    }

    public bool IsActive(DateTime utcNow)
    {
        return RevokedAt == null && ExpiresAt > utcNow;
    }

    public void Revoke(DateTime utcNow)
    {
        RevokedAt ??= utcNow;
    }
}
