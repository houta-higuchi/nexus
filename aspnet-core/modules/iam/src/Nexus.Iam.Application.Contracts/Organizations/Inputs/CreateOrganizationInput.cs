using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Nexus.Iam.Organizations;

public sealed class CreateOrganizationInput
{
    private readonly string _name;
    private readonly string _kind;
    private readonly Guid? _parentId;

    public CreateOrganizationInput(string name, string kind, Guid? parentId)
    {
        _name = name;
        _kind = kind;
        _parentId = parentId;
    }

    [Required, StringLength(100)]
    public string Name { get { return _name; } init { _name = value; } }

    [Required, StringLength(32)]
    public string Kind { get { return _kind; } init { _kind = value; } }

    public Guid? ParentId { get { return _parentId; } init { _parentId = value; } }
}
