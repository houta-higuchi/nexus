namespace Nexus.File.FileReads;

public sealed class SourcePageDto
{
    private readonly SourceRevisionDto actual;
    private readonly int page;
    private readonly SourceMemberDto[] items;
    private readonly string? nextCursor;
    private readonly bool complete;

    public SourcePageDto(SourceRevisionDto actual, int page, SourceMemberDto[] items, string? nextCursor, bool complete)
    {
        this.actual = actual;
        this.page = page;
        this.items = items;
        this.nextCursor = nextCursor;
        this.complete = complete;
    }

    public SourceRevisionDto Actual { get { return actual; } }
    public int Page { get { return page; } }
    public SourceMemberDto[] Items { get { return items; } }
    public string? NextCursor { get { return nextCursor; } }
    public bool Complete { get { return complete; } }
}
