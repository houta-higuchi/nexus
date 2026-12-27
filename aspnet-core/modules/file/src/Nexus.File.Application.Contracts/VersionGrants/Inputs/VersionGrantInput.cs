using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Nexus.File.VersionGrants;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public class VersionGrantInput : IValidatableObject
{
    private Guid role;
    private Guid? organization;
    private string scope = null!;
    private string purpose = null!;

    public required Guid RoleId { get { return role; } init { role = value; } }
    public required Guid? OrganizationId { get { return organization; } init { organization = value; } }
    public required string Scope { get { return scope; } init { scope = value; } }
    public required string Purpose { get { return purpose; } init { purpose = value; } }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (RoleId == Guid.Empty || OrganizationId == Guid.Empty ||
            Scope != (OrganizationId.HasValue ? "organization" : "global") ||
            Purpose is not ("qa" or "preview" or "download" or "index") ||
            Purpose == "index" && OrganizationId.HasValue ||
            this is WholeGrantInput whole && whole.VersionScope != "wholeFile")
            yield return new ValidationResult("请检查许可参数与版本范围。");
    }
}
