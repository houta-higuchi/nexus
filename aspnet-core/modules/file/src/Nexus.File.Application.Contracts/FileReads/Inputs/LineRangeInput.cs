namespace Nexus.File.FileReads;

public sealed class LineRangeInput
{
    private readonly int first;
    private readonly int last;

    public LineRangeInput(int first, int last)
    {
        this.first = first;
        this.last = last;
    }

    public int First { get { return first; } }
    public int Last { get { return last; } }
}
