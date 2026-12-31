using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Nexus.File.Recognition;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class SaveSchemeDraftInput : IValidatableObject
{
    private readonly long _revision;
    private readonly string _name;
    private readonly IReadOnlyList<FilenameRuleInput> _rules;
    private readonly FilenameConditionsInput? _advanced;

    public SaveSchemeDraftInput(
        long revision,
        string name,
        IReadOnlyList<FilenameRuleInput> rules,
        FilenameConditionsInput? advanced)
    {
        _revision = revision;
        _name = name;
        _rules = rules;
        _advanced = advanced;
    }

    [Range(0, long.MaxValue)]
    public long Revision
    {
        get { return _revision; }
    }

    [Required, StringLength(SchemeDraftLimits.MaxNameLength)]
    public string Name
    {
        get { return _name; }
    }

    [Required]
    public IReadOnlyList<FilenameRuleInput> Rules
    {
        get { return _rules; }
    }

    public FilenameConditionsInput? Advanced
    {
        get { return _advanced; }
    }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Rules != null && (Rules.Count is 0 or > SchemeDraftLimits.MaxRules ||
            Rules.Any(rule => rule == null || rule.TagId == Guid.Empty) ||
            Rules.DistinctBy(rule => rule.TagId).Count() != Rules.Count))
            yield return new ValidationResult("请检查文件名规则数量和目标分类。", [nameof(Rules)]);
    }
}
