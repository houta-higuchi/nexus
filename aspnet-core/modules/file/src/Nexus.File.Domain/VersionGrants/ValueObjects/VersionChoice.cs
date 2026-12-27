namespace Nexus.File.VersionGrants;

public sealed class VersionChoice
{
    private Guid file;
    private Guid version;
    private string name;
    private int number;
    private string type;
    private bool current;
    private long revision;

    public VersionChoice(Guid file, Guid version, string name, int number, string type, bool current, long revision)
    {
        this.file = file;
        this.version = version;
        this.name = name;
        this.number = number;
        this.type = type;
        this.current = current;
        this.revision = revision;
    }

    public Guid File { get { return file; } private set { file = value; } }
    public Guid Version { get { return version; } private set { version = value; } }
    public string Name { get { return name; } private set { name = value; } }
    public int Number { get { return number; } private set { number = value; } }
    public string Type { get { return type; } private set { type = value; } }
    public bool Current { get { return current; } private set { current = value; } }
    public long Revision { get { return revision; } private set { revision = value; } }
}
