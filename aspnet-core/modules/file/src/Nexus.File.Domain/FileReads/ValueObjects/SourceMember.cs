namespace Nexus.File.FileReads;

public sealed class SourceMember
{
    private readonly Guid fileId;
    private readonly string? name;
    private readonly string type;
    private readonly Guid[][] directories;
    private readonly Guid[] tags;
    private readonly Guid[] versions;
    private readonly Guid? current;

    public SourceMember(Guid fileId, string? name, string type, Guid[][] directories, Guid[] tags, Guid[] versions, Guid? current)
    {
        this.fileId = fileId;
        this.name = name;
        this.type = type;
        this.directories = directories;
        this.tags = tags;
        this.versions = versions;
        this.current = current;
    }

    public Guid FileId { get { return fileId; } }
    public string? Name { get { return name; } }
    public string Type { get { return type; } }
    public Guid[][] Directories { get { return directories; } }
    public Guid[] Tags { get { return tags; } }
    public Guid[] Versions { get { return versions; } }
    public Guid? Current { get { return current; } }
}
