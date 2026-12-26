namespace Nexus.File.VersionGrants;

public sealed class VersionGrantListDto
{
    private readonly VersionGrantDto[] items;
    private readonly bool create;

    public VersionGrantListDto(VersionGrantDto[] items, bool canCreate)
    {
        this.items = items;
        create = canCreate;
    }

    public VersionGrantDto[] Items { get { return items; } }
    public bool CanCreate { get { return create; } }
}
