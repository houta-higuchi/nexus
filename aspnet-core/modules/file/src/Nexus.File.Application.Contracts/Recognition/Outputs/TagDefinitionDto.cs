using System.Text.Json.Serialization;

namespace Nexus.File.Recognition;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class TagDefinitionDto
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

    public TagDefinitionDto(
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
        _aliases = aliases ?? throw new ArgumentNullException(nameof(aliases));
        _exclusions = exclusions ?? throw new ArgumentNullException(nameof(exclusions));
        _positiveExamples = positiveExamples ?? throw new ArgumentNullException(nameof(positiveExamples));
        _negativeExamples = negativeExamples ?? throw new ArgumentNullException(nameof(negativeExamples));
        _pattern = pattern;
        _cardinality = cardinality;
        _allowNewValues = allowNewValues;
        _updatePolicy = updatePolicy;
        _scopeId = scopeId;
        _enabled = enabled;
    }

    public string Meaning
    {
        get { return _meaning; }
    }

    public IReadOnlyList<string> Aliases
    {
        get { return _aliases; }
    }

    public IReadOnlyList<string> Exclusions
    {
        get { return _exclusions; }
    }

    public IReadOnlyList<string> PositiveExamples
    {
        get { return _positiveExamples; }
    }

    public IReadOnlyList<string> NegativeExamples
    {
        get { return _negativeExamples; }
    }

    public string? Pattern
    {
        get { return _pattern; }
    }

    public string Cardinality
    {
        get { return _cardinality; }
    }

    public bool AllowNewValues
    {
        get { return _allowNewValues; }
    }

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
}
