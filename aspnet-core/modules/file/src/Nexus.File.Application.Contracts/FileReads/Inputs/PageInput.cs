namespace Nexus.File.FileReads;

public sealed class PageInput
{
    private readonly int page;

    public PageInput(int page)
    {
        this.page = page;
    }

    public int Page { get { return page; } }
}
