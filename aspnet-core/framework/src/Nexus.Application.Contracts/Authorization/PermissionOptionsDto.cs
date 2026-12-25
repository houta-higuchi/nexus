using System.Text.Json.Serialization;

namespace Nexus.Application.Contracts.Authorization;

public sealed class PermissionOptionsDto
{
    private readonly PermissionOptionDto[] items;
    private readonly string? nextCursor;

    public PermissionOptionsDto(PermissionOptionDto[] items, string? nextCursor)
    {
        this.items = items;
        this.nextCursor = nextCursor;
    }

    public PermissionOptionDto[] Items { get { return items; } }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? NextCursor { get { return nextCursor; } }
}
