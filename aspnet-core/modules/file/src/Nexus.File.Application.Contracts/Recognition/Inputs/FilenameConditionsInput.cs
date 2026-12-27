using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Nexus.File.Recognition;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class FilenameConditionsInput : IValidatableObject
{
    private readonly IReadOnlyList<string> _required;
    private readonly IReadOnlyList<string> _any;
    private readonly IReadOnlyList<string> _excluded;

    public FilenameConditionsInput(
        IReadOnlyList<string> required,
        IReadOnlyList<string> any,
        IReadOnlyList<string> excluded)
    {
        _required = required;
        _any = any;
        _excluded = excluded;
    }

    [Required]
    public IReadOnlyList<string> Required
    {
        get { return _required; }
    }

    [Required]
    public IReadOnlyList<string> Any
    {
        get { return _any; }
    }

    [Required]
    public IReadOnlyList<string> Excluded
    {
        get { return _excluded; }
    }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Required == null || Any == null || Excluded == null) yield break;
        if ((long)Required.Count + Any.Count + Excluded.Count > SchemeDraftLimits.MaxConditions ||
            Required.Concat(Any).Concat(Excluded).Any(pattern =>
                string.IsNullOrWhiteSpace(pattern) || pattern.Length > SchemeDraftLimits.MaxPatternLength))
            yield return new ValidationResult("请检查文件名条件的数量与长度。");
    }
}
