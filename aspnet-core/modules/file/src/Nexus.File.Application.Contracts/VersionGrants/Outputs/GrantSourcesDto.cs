namespace Nexus.File.VersionGrants;

public sealed class GrantSourcesDto
{
    private readonly GrantSourceDto[] items;
    private readonly string[] allowedActions;

    public GrantSourcesDto(GrantSourceDto[] items, string[] allowedActions)
    {
        this.items = items;
        this.allowedActions = allowedActions;
    }

    public GrantSourceDto[] Items { get { return items; } }
    public string[] AllowedActions { get { return allowedActions; } }
}
