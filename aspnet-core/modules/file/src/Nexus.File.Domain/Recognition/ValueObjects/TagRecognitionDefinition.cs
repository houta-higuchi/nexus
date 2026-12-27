using System.Text.RegularExpressions;
using Nexus.File.Errors;
using Volo.Abp;

namespace Nexus.File.Recognition;

public sealed class TagRecognitionDefinition
{
    private readonly string _meaning;
    private readonly IReadOnlyList<string> _aliases;
    private readonly IReadOnlyList<string> _exclusions;
    private readonly IReadOnlyList<string> _positiveExamples;
    private readonly IReadOnlyList<string> _negativeExamples;
    private readonly string? _pattern;
    private readonly Regex? _format;
    private readonly string _cardinality;
    private readonly bool _allowNewValues;
    private readonly string _updatePolicy;
    private readonly Guid? _scopeId;
    private readonly bool _enabled;

    public TagRecognitionDefinition(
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
        bool enabled = false)
    {
        if (!ValidText(meaning) || cardinality is not ("Single" or "Multiple") ||
            updatePolicy is not ("Review" or "AddOnly" or "Update" or "Remove") ||
            allowNewValues && pattern == null || scopeId == Guid.Empty)
            throw new BusinessException(TagProfileErrorCodes.Invalid);
        _meaning = meaning;
        _aliases = CopyTerms(aliases);
        _exclusions = CopyTerms(exclusions);
        _positiveExamples = CopyTerms(positiveExamples);
        _negativeExamples = CopyTerms(negativeExamples);
        _pattern = pattern;
        _cardinality = cardinality;
        _allowNewValues = allowNewValues;
        _updatePolicy = updatePolicy;
        _scopeId = scopeId;
        _enabled = enabled;
        if (_aliases.Intersect(_exclusions, StringComparer.OrdinalIgnoreCase).Any() ||
            _positiveExamples.Intersect(_negativeExamples, StringComparer.Ordinal).Any())
            throw new BusinessException(TagProfileErrorCodes.Invalid);

        if (pattern != null) _format = ValidateFormat(pattern);
    }

    private static bool ValidText(string value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= TagDefinitionLimits.MaxTextLength && !value.Contains('\0');

    private static IReadOnlyList<string> CopyTerms(IReadOnlyList<string> source)
    {
        if (source == null || source.Count > TagDefinitionLimits.MaxTerms || source.Any(term => !ValidText(term)) ||
            source.Distinct(StringComparer.Ordinal).Count() != source.Count)
            throw new BusinessException(TagProfileErrorCodes.Invalid);
        return Array.AsReadOnly(source.ToArray());
    }

    internal bool MatchesFormat(string value) => _format == null || _format.IsMatch(value);

    internal bool Excludes(string value) =>
        _negativeExamples.Contains(value) ||
        _exclusions.Any(term => value.Contains(term, StringComparison.OrdinalIgnoreCase));

    private Regex ValidateFormat(string pattern)
    {
        if (!ValidText(pattern) || pattern.Length > TagDefinitionLimits.MaxPatternLength)
            throw new BusinessException(TagProfileErrorCodes.Invalid);
        try
        {
            const RegexOptions options = RegexOptions.NonBacktracking | RegexOptions.CultureInvariant;
            var timeout = TimeSpan.FromSeconds(2);
            // Parse the original pattern first so unmatched parentheses cannot close the outer group.
            var patternRegex = new Regex(pattern, options, timeout);
            if (patternRegex.IsMatch(string.Empty))
                throw new BusinessException(TagProfileErrorCodes.Invalid);

            var format = new Regex(@"\A(?:" + pattern + @")\z", options, timeout);
            if (_positiveExamples.Any(value => !format.IsMatch(value)))
                throw new BusinessException(TagProfileErrorCodes.Invalid);
            return format;
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or RegexMatchTimeoutException)
        {
            throw new BusinessException(TagProfileErrorCodes.Invalid);
        }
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

    public bool Enabled
    {
        get { return _enabled; }
    }

    public Guid? ScopeId
    {
        get { return _scopeId; }
    }
}
