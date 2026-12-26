namespace Nexus.File.VersionGrants;

public sealed class VersionChoice
{
    private readonly Guid file;
    private readonly Guid version;
    private readonly string name;
    private readonly int number;
    private readonly string type;
    private readonly bool current;
    private readonly Guid grant;

    public VersionChoice(Guid file, Guid version, string name, int number, string type, bool current, Guid grant)
    {
        this.file = file;
        this.version = version;
        this.name = name;
        this.number = number;
        this.type = type;
        this.current = current;
        this.grant = grant;
    }

    public Guid File { get { return file; } }
    public Guid Version { get { return version; } }
    public string Name { get { return name; } }
    public int Number { get { return number; } }
    public string Type { get { return type; } }
    public bool Current { get { return current; } }
    public Guid Grant { get { return grant; } }
}
