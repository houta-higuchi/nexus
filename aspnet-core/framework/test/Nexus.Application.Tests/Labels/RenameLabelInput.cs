using System.ComponentModel.DataAnnotations;

namespace Nexus.Application.Tests.Labels;

public sealed class RenameLabelInput
{
    private readonly string _name;

    public RenameLabelInput(string name)
    {
        _name = name;
    }

    [Required]
    public string Name
    {
        get { return _name; }
    }
}
