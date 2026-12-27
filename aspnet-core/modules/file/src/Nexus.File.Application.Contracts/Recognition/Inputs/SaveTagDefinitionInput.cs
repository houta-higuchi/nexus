using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Nexus.File.Recognition;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class SaveTagDefinitionInput : IValidatableObject
{
    private readonly string _meaning;
    private readonly IReadOnlyList<string> _aliases;
    private readonly IReadOnlyList<string> _exclusions;
    private readonly IReadOnlyList<string> _positiveExamples;
    private readonly IReadOnlyList<string> _negativeExamples;
    private readonly string? _pattern;
    private readonly string _cardinality;
    private readonly bool _allowNewValues;
    private readonly string _updatePolicy;
    private readonly Guid? _scopeId;
    private readonly bool _enabled;

    public SaveTagDefinitionInput(
        string meaning,
        IReadOnlyList<string> aliases,
        IReadOnlyList<string> exclusions,
        IReadOnlyList<string> positiveExamples,
        IReadOnlyList<string> negativeExamples,
        string? pattern,
        string cardinality,
        bool allowNewValues,
        string updatePolicy,
        Guid? scopeId,
        bool enabled)
    {
        _meaning = meaning;
        _aliases = aliases;
        _exclusions = exclusions;
        _positiveExamples = positiveExamples;
        _negativeExamples = negativeExamples;
        _pattern = pattern;
        _cardinality = cardinality;
        _allowNewValues = allowNewValues;
        _updatePolicy = updatePolicy;
        _scopeId = scopeId;
        _enabled = enabled;
    }

    [Required, StringLength(TagDefinitionLimits.MaxTextLength)]
    public string Meaning
    {
        get { return _meaning; }
    }

    [Required]
    public IReadOnlyList<string> Aliases
    {
        get { return _aliases; }
    }

    [Required]
    public IReadOnlyList<string> Exclusions
    {
        get { return _exclusions; }
    }

    [Required]
    public IReadOnlyList<string> PositiveExamples
    {
        get { return _positiveExamples; }
    }

    [Required]
    public IReadOnlyList<string> NegativeExamples
    {
        get { return _negativeExamples; }
    }

    [StringLength(TagDefinitionLimits.MaxPatternLength)]
    public string? Pattern
    {
        get { return _pattern; }
    }

    [Required, AllowedValues("Single", "Multiple")]
    public string Cardinality
    {
        get { return _cardinality; }
    }

    public bool AllowNewValues
    {
        get { return _allowNewValues; }
    }

    [Required, AllowedValues("Review", "AddOnly", "Update", "Remove")]
    public string UpdatePolicy
    {
        get { return _updatePolicy; }
    }

    public Guid? ScopeId
    {
        get { return _scopeId; }
    }

    public bool Enabled
    {
        get { return _enabled; }
    }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (ScopeId == Guid.Empty)
            yield return new ValidationResult("业务范围标识不能为空。", [nameof(ScopeId)]);
        if (Meaning?.Contains('\0') == true)
            yield return new ValidationResult("业务含义包含无效字符。", [nameof(Meaning)]);
        if ((AllowNewValues || Pattern != null) && (string.IsNullOrWhiteSpace(Pattern) || Pattern.Contains('\0')))
            yield return new ValidationResult("请填写有效的子值格式。", [nameof(Pattern)]);

        foreach (var (name, terms) in new[]
        {
            (nameof(Aliases), Aliases), (nameof(Exclusions), Exclusions),
            (nameof(PositiveExamples), PositiveExamples), (nameof(NegativeExamples), NegativeExamples)
        })
        {
            if (terms != null && (terms.Count > TagDefinitionLimits.MaxTerms ||
                terms.Any(term => string.IsNullOrWhiteSpace(term) || term.Length > TagDefinitionLimits.MaxTextLength ||
                    term.Contains('\0'))))
                yield return new ValidationResult("请检查条目数量、内容及长度。", [name]);
        }
    }
}
