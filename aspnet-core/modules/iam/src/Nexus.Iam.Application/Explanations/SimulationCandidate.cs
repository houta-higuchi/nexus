using Nexus.Iam.Roles;

namespace Nexus.Iam.Explanations;

internal sealed class SimulationCandidate
{
    private readonly RoleFeatures state;
    private readonly RowPolicy? policy;
    private readonly SimulationMemberDto[] members;

    public SimulationCandidate(RoleFeatures state, RowPolicy? policy, SimulationMemberDto[] members)
    {
        this.state = state;
        this.policy = policy;
        this.members = members;
    }

    public RowPolicy? Policy { get { return policy; } }

    public void Apply(Guid subject, List<RoleScope> sources)
    {
        sources.RemoveAll(s => s.RoleId == state.RoleId &&
            s.Feature.StartsWith(state.Application + ":", StringComparison.Ordinal));
        foreach (var member in members.Where(m => m.Subject == subject && m.Role == state.RoleId))
        foreach (var feature in state.Features)
            sources.Add(new RoleScope(state.Application + ":" + feature, member.Organization, "", "", "",
                settings: state, origin: member.Source));
    }
}
