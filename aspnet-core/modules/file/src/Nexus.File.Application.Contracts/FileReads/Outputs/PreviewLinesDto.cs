namespace Nexus.File.FileReads;

public sealed class PreviewLinesDto
{
    private readonly int first;
    private readonly string[] lines;

    public PreviewLinesDto(int first, string[] lines)
    {
        this.first = first;
        this.lines = lines;
    }

    public int First { get { return first; } }
    public string[] Lines { get { return lines; } }
}
