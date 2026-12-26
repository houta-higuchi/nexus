namespace Nexus.Iam.Explanations;

public sealed class SimulationRecordDto
{
    private readonly string _change;
    private readonly ExplanationDto _before;
    private readonly ExplanationDto _after;

    public SimulationRecordDto(string change, ExplanationDto before, ExplanationDto after)
    {
        _change = change;
        _before = before;
        _after = after;
    }

    public string Change { get { return _change; } }
    public ExplanationDto Before { get { return _before; } }
    public ExplanationDto After { get { return _after; } }
}
