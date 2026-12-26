namespace Nexus.Iam.Machines;

public sealed class MachineRoleDto
{
    private readonly Guid _id;
    private readonly string _name;
    private readonly string[] _machineSubjects;

    public MachineRoleDto(Guid id,
        string name,
        string[] machineSubjects)
    {
        _id = id;
        _name = name;
        _machineSubjects = machineSubjects;
    }

    public Guid Id { get { return _id; } }
    public string Name { get { return _name; } }
    public string[] MachineSubjects { get { return _machineSubjects; } }
}
