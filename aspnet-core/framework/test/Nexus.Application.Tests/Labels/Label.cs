using Volo.Abp.Domain.Entities;

namespace Nexus.Application.Tests.Labels;

public class Label : BasicAggregateRoot<Guid>
{
    private string _name;
    private string _internalNote;

    public Label(Guid id, string name) : base(id)
    {
        _name = name.Trim();
        _internalNote = "private";
    }

    public string Name
    {
        get { return _name; }
        private set { _name = value; }
    }

    public string InternalNote
    {
        get { return _internalNote; }
        private set { _internalNote = value; }
    }

    public void Rename(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name.Trim();
    }
}
