using Volo.Abp.Domain.Entities;

namespace Nexus.Iam.Entities;

public class RevokedToken : Entity<Guid>
{
    public string JtiHash { get; set; } = string.Empty;

    public Guid UserId { get; set; }

    public string ClientId { get; set; } = string.Empty;

    public DateTime ExpiresAt { get; set; }

    public DateTime RevokedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    protected RevokedToken()
    {
    }

    public RevokedToken(
        Guid id,
        string jtiHash,
        Guid userId,
        string clientId,
        DateTime expiresAt,
        DateTime revokedAt,
        DateTime? createdAt = null)
        : base(id)
    {
        JtiHash = jtiHash;
        UserId = userId;
        ClientId = clientId;
        ExpiresAt = expiresAt;
        RevokedAt = revokedAt;
        CreatedAt = createdAt ?? DateTime.UtcNow;
    }
}
