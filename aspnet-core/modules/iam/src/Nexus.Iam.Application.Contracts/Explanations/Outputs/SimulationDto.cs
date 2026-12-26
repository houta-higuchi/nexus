using Nexus.Iam.Roles;

namespace Nexus.Iam.Explanations;

public sealed class SimulationDto
{
    private readonly RoleDetailDto[] _roles;
    private readonly SimulationMemberDto[] _members;
    private readonly SimulationRecordDto[] _records;
    private readonly bool _incomplete;
    private readonly string _baseline;

    public SimulationDto(RoleDetailDto[] roles, SimulationMemberDto[] members, SimulationRecordDto[] records, bool incomplete,
        string baseline)
    {
        _baseline = baseline;
        _roles = roles;
        _members = members;
        _records = records;
        _incomplete = incomplete;
    }

    public RoleDetailDto[] Roles { get { return _roles; } }
    public SimulationMemberDto[] Members { get { return _members; } }
    public SimulationRecordDto[] Records { get { return _records; } }
    public string Baseline { get { return _baseline; } }
    public bool Incomplete { get { return _incomplete; } }
}
