namespace Nexus.File.Recognition;

public sealed class SchemeSelectionDto
{
    private readonly long _selectionRevision;
    private readonly long? _currentRevision;
    private readonly string? _unavailableReason;

    public SchemeSelectionDto(
        long selectionRevision,
        long? currentRevision,
        string? unavailableReason = null)
    {
        _selectionRevision = selectionRevision;
        _currentRevision = currentRevision;
        _unavailableReason = unavailableReason;
    }

    public long SelectionRevision
    {
        get { return _selectionRevision; }
    }

    public long? CurrentRevision
    {
        get { return _currentRevision; }
    }

    public string? UnavailableReason
    {
        get { return _unavailableReason; }
    }
}
