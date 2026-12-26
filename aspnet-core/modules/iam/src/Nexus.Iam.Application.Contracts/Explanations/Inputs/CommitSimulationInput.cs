using System.ComponentModel.DataAnnotations;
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

    [Required]
    public SimulationInput Simulation { get { return _simulation; } }
    [Required, MaxLength(64)]
    public string Baseline { get { return _baseline; } }
}
