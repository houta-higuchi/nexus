namespace Nexus.Application.Contracts.Authorization;

public sealed class ExplanationRow
{
    private readonly Guid _organization;
    private readonly Guid _owner;
    private readonly int _level;
    private readonly bool _subjectAllowed;
    private readonly Guid _project;
    private readonly bool _managerMember;
    private readonly bool _subjectMember;

    public ExplanationRow(Guid organization, Guid owner, int level = 0, bool subjectAllowed = true,
        Guid project = default, bool managerMember = false, bool subjectMember = false)
    {
        _organization = organization;
        _owner = owner;
        _level = level;
        _subjectAllowed = subjectAllowed;
        _project = project;
        _managerMember = managerMember;
        _subjectMember = subjectMember;
    }

    public Guid Organization { get { return _organization; } }
    public Guid Owner { get { return _owner; } }
    public bool SubjectAllowed { get { return _subjectAllowed; } }
    public Guid Project { get { return _project; } }
    public bool ManagerMember { get { return _managerMember; } }
    public bool SubjectMember { get { return _subjectMember; } }
    public int Level { get { return _level; } }
}
