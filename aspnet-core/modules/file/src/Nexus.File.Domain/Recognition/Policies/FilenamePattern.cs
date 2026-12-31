using System.Text.RegularExpressions;
using Nexus.File.Errors;
using Volo.Abp;

namespace Nexus.File.Recognition;

internal static class FilenamePattern
{
    public static Regex Parse(string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern) || pattern.Length > SchemeDraftLimits.MaxPatternLength ||
            pattern.Contains('\0'))
            throw new BusinessException(SchemeDraftErrorCodes.Invalid);
        try
        {
            var regex = new Regex(pattern, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(2));
            if (regex.IsMatch(string.Empty)) throw new BusinessException(SchemeDraftErrorCodes.Invalid);
            return regex;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or RegexMatchTimeoutException)
        {
            throw new BusinessException(SchemeDraftErrorCodes.Invalid);
        }
    }
}
