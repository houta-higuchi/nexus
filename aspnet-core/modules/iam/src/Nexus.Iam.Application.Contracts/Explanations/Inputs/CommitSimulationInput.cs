using System.Text.Json.Serialization;

namespace Nexus.Iam.Explanations;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CommitSimulationInput
{
    private readonly SimulationInput _simulation;
    private readonly string _baseline;

    public CommitSimulationInput(SimulationInput simulation, string baseline)
    {
        _simulation = simulation;
        _baseline = baseline;
    }

    public SimulationInput Simulation { get { return _simulation; } }
    public string Baseline { get { return _baseline; } }
}
