namespace Nexus.Iam.Explanations;

public sealed class SimulationMemberDto
{
    private readonly Guid _subject;
    private readonly Guid? _organization;
    private readonly Guid _role;
    private readonly string _source;

    public SimulationMemberDto(Guid subject, Guid? organization, Guid role, string source)
    {
        _subject = subject;
        _organization = organization;
        _role = role;
        _source = source;
    }

    public Guid Subject { get { return _subject; } }
    public Guid? Organization { get { return _organization; } }
    public Guid Role { get { return _role; } }
    public string Source { get { return _source; } }
}
