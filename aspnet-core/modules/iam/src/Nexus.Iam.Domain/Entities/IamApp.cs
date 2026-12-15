using Volo.Abp.Domain.Entities;

namespace Nexus.Iam.Entities;

public class IamApp : Entity<Guid>
{
    public string Name { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;

    public string Url { get; set; } = string.Empty;

    public string? Description { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    protected IamApp()
    {
    }

    public IamApp(
        Guid id,
        string name,
        string code,
        string url,
        string? description = null,
        DateTime? createdAt = null,
        DateTime? updatedAt = null)
        : base(id)
    {
        Name = name;
        Code = code;
        Url = url;
        Description = description;
        var now = DateTime.UtcNow;
        CreatedAt = createdAt ?? now;
        UpdatedAt = updatedAt ?? CreatedAt;
    }

    public void Update(string name, string url, string? description)
    {
        Name = name;
        Url = url;
        Description = description;
        UpdatedAt = DateTime.UtcNow;
    }
}
