using System.Text.RegularExpressions;
using Nexus.File.Errors;
using Volo.Abp;

namespace Nexus.File.Recognition;

public sealed class FilenameRule
{
    private readonly Guid _tagId;
    private readonly Regex _pattern;

    public FilenameRule(
        Guid tagId,
        string pattern)
    {
        if (tagId == Guid.Empty) throw new BusinessException(SchemeDraftErrorCodes.Invalid);
        _pattern = FilenamePattern.Parse(pattern);
        _tagId = tagId;
    }

    public Guid TagId
    {
        get { return _tagId; }
    }

    public string Pattern
    {
        get { return _pattern.ToString(); }
    }

    internal IReadOnlyList<FilenameField> Extract(string filename, TagRecognitionDefinition definition)
    {
        try
        {
            var fields = new List<FilenameField>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match match in _pattern.Matches(filename))
            {
                if (string.IsNullOrWhiteSpace(match.Value) || !seen.Add(match.Value)) continue;
                if (!definition.MatchesFormat(match.Value))
                    fields.Add(new FilenameField(TagId, null, match.Index, "InvalidFormat"));
                else if (definition.Excludes(match.Value))
                    fields.Add(new FilenameField(TagId, null, match.Index, "ExcludedValue"));
                else
                    fields.Add(new FilenameField(TagId, match.Value, match.Index, "Matched"));
            }
            if (fields.Count == 0) return [new FilenameField(TagId, null, null, "Missing")];
            if (definition.Cardinality == "Single" && fields.Count(field => field.IsMatched()) > 1)
            {
                var first = fields.FindIndex(field => field.IsMatched());
                fields.RemoveAll(field => field.IsMatched());
                fields.Insert(first, new FilenameField(TagId, null, null, "Ambiguous"));
            }
            return fields;
        }
        catch (RegexMatchTimeoutException)
        {
            throw new BusinessException(SchemeDraftErrorCodes.Timeout);
        }
    }
}
