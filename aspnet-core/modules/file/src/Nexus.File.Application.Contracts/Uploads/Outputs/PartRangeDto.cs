namespace Nexus.File.Uploads;

public sealed class PartRangeDto
{
    private readonly int _start;
    private readonly int _end;

    public PartRangeDto(int start, int end)
    {
        _start = start;
        _end = end;
    }

    public int Start
    {
        get { return _start; }
    }

    public int End
    {
        get { return _end; }
    }
}
