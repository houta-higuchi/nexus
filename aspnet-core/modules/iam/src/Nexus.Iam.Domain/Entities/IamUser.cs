using Volo.Abp.Domain.Entities;

namespace Nexus.Iam.Entities;

public class IamUser : Entity<Guid>
{
    public string Username { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    public int TokenVersion { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    protected IamUser()
    {
    }

    public IamUser(
        Guid id,
        string username,
        string displayName,
        string passwordHash,
        bool enabled = true,
        int tokenVersion = 0,
        DateTime? createdAt = null,
        DateTime? updatedAt = null)
        : base(id)
    {
        Username = username;
        DisplayName = displayName;
        PasswordHash = passwordHash;
        Enabled = enabled;
        TokenVersion = tokenVersion;
        var now = DateTime.UtcNow;
        CreatedAt = createdAt ?? now;
        UpdatedAt = updatedAt ?? CreatedAt;
    }

    public void IncrementTokenVersion()
    {
        TokenVersion++;
        UpdatedAt = DateTime.UtcNow;
    }

    public void SetPassword(string passwordHash)
    {
        PasswordHash = passwordHash;
        UpdatedAt = DateTime.UtcNow;
    }
}
