using System.Text.RegularExpressions;
using Nexus.File.Errors;
using Volo.Abp;

namespace Nexus.File.Recognition;

public sealed class FilenameConditions
{
    private readonly Regex[] _required;
    private readonly Regex[] _any;
    private readonly Regex[] _excluded;

    public FilenameConditions(IReadOnlyList<string> required, IReadOnlyList<string> any, IReadOnlyList<string> excluded)
    {
        if (required == null || any == null || excluded == null ||
            (long)required.Count + any.Count + excluded.Count > SchemeDraftLimits.MaxConditions)
            throw new BusinessException(SchemeDraftErrorCodes.Invalid);
        _required = required.Select(FilenamePattern.Parse).ToArray();
        _any = any.Select(FilenamePattern.Parse).ToArray();
        _excluded = excluded.Select(FilenamePattern.Parse).ToArray();
    }

    public string Evaluate(string filename)
    {
        if (string.IsNullOrWhiteSpace(filename) || filename.Length > SchemeDraftLimits.MaxFilenameLength ||
            filename.IndexOfAny(['/', '\\', '\0']) >= 0)
            throw new BusinessException(SchemeDraftErrorCodes.Invalid);
        try
        {
            bool Matches(Regex pattern) => pattern.IsMatch(filename);
            if (_excluded.Any(Matches)) return "Excluded";
            if (!_required.All(Matches)) return "RequiredMissing";
            if (_any.Length > 0 && !_any.Any(Matches)) return "AlternativeMissing";
            return "Applicable";
        }
        catch (RegexMatchTimeoutException)
        {
            throw new BusinessException(SchemeDraftErrorCodes.Timeout);
        }
    }

    public IReadOnlyList<string> Required
    {
        get { return _required.Select(regex => regex.ToString()).ToArray(); }
    }

    public IReadOnlyList<string> Any
    {
        get { return _any.Select(regex => regex.ToString()).ToArray(); }
    }

    public IReadOnlyList<string> Excluded
    {
        get { return _excluded.Select(regex => regex.ToString()).ToArray(); }
    }
}
