using Nexus.File.Errors;
using Volo.Abp;

namespace Nexus.File.Recognition;

public sealed class FilenameScheme
{
    private readonly string _name;
    private readonly IReadOnlyList<FilenameRule> _rules;
    private readonly FilenameConditions _conditions;

    public FilenameScheme(
        string name,
        IReadOnlyList<FilenameRule> rules,
        FilenameConditions conditions)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > SchemeDraftLimits.MaxNameLength || name.Contains('\0') ||
            rules == null || rules.Count is 0 or > SchemeDraftLimits.MaxRules || rules.Any(rule => rule == null) ||
            rules.DistinctBy(rule => rule.TagId).Count() != rules.Count || conditions == null)
            throw new BusinessException(SchemeDraftErrorCodes.Invalid);
        _name = name;
        _rules = Array.AsReadOnly(rules.ToArray());
        _conditions = conditions;
    }

    public string Name
    {
        get { return _name; }
    }

    public IReadOnlyList<FilenameRule> Rules
    {
        get { return _rules; }
    }

    public FilenameConditions Conditions
    {
        get { return _conditions; }
    }

    public IReadOnlyList<FilenameField> Preview(string filename, IReadOnlyDictionary<Guid, TagRecognitionDefinition> definitions,
        out string reason)
    {
        if (_rules.Any(rule => !definitions.TryGetValue(rule.TagId, out var definition) || !definition.Enabled))
            throw new BusinessException(SchemeDraftErrorCodes.TargetUnavailable);
        reason = _conditions.Evaluate(filename);
        if (reason != "Applicable") return [];
        return _rules.SelectMany(rule => rule.Extract(filename, definitions[rule.TagId])).ToArray();
    }
}
