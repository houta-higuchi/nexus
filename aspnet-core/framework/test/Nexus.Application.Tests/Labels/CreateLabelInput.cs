using System.ComponentModel.DataAnnotations;

namespace Nexus.Application.Tests.Labels;

public sealed class CreateLabelInput
{
    private readonly string _name;

    public CreateLabelInput(string name)
    {
        _name = name;
    }

    [Required]
    public string Name
    {
        get { return _name; }
    }
}
