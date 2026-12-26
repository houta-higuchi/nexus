using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Nexus.Iam.Roles;

namespace Nexus.Iam.Explanations;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class SimulationInput
{
    private readonly Guid _role;
    private readonly string _application;
    private readonly UpdateFeaturesInput _change;
    private readonly ExplainPermissionInput[] _samples;

    public SimulationInput(Guid role, string application, UpdateFeaturesInput change, ExplainPermissionInput[] samples)
    {
        _role = role;
        _application = application;
        _change = change;
        _samples = samples;
    }

    public Guid Role { get { return _role; } }
    [Required]
    public string Application { get { return _application; } }
    [Required]
    public UpdateFeaturesInput Change { get { return _change; } }
    [Required, MaxLength(20)]
    public ExplainPermissionInput[] Samples { get { return _samples; } }
}
