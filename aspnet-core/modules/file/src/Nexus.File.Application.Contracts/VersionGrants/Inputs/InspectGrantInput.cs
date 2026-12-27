using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Nexus.File.VersionGrants;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class InspectGrantInput : IValidatableObject
{
    private Guid userId;
    private string purpose = null!;

    public required Guid UserId { get { return userId; } init { userId = value; } }
    public required string Purpose { get { return purpose; } init { purpose = value; } }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (UserId == Guid.Empty || Purpose is not ("qa" or "preview" or "download"))
            yield return new ValidationResult("请检查许可参数与版本范围。");
    }
}
