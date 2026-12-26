namespace Nexus.File.FileReads;

public sealed class SourcePageInput
{
    private readonly SourceRevisionDto expected;
    private readonly string? cursor;

    public SourcePageInput(SourceRevisionDto expected, string? cursor)
    {
        this.expected = expected;
        this.cursor = cursor;
    }

    public SourceRevisionDto Expected { get { return expected; } }
    public string? Cursor { get { return cursor; } }
}
