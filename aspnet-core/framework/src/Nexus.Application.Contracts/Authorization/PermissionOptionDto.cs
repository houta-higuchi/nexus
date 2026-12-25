namespace Nexus.Application.Contracts.Authorization;

public sealed class PermissionOptionDto
{
    private readonly Guid code;
    private readonly string name;

    public PermissionOptionDto(Guid code, string name)
    {
        this.code = code;
        this.name = name;
    }

    public Guid Code { get { return code; } }
    public string Name { get { return name; } }
}
