using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Nexus.File.VersionGrants;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ServiceGrantInput : IValidatableObject
{
    private Guid role;
    private Guid? version;
    private string principal = null!;
    private string scope = null!;
    private string purpose = null!;

    public required Guid RoleId { get { return role; } init { role = value; } }
    public Guid? VersionId { get { return version; } init { version = value; } }
    public required string Principal { get { return principal; } init { principal = value; } }
    public required string VersionScope { get { return scope; } init { scope = value; } }
    public required string Purpose { get { return purpose; } init { purpose = value; } }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (RoleId == Guid.Empty || VersionId == Guid.Empty ||
            VersionScope != (VersionId.HasValue ? "fixed" : "wholeFile") ||
            Principal is not ("online" or "worker") ||
            Purpose != "qa" && !(Principal == "online" && Purpose is "preview" or "download"))
            yield return new ValidationResult("请检查许可参数与版本范围。");
    }
}
