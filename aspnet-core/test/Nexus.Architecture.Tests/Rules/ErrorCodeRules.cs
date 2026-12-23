using System.Text.RegularExpressions;

namespace Nexus.Architecture.Tests.Rules;

internal static class ErrorCodeRules
{
    public static IEnumerable<string> InvalidOrDuplicate(IEnumerable<string> codes)
    {
        const string pattern = @"\ANexus(?:\.[A-Za-z][A-Za-z0-9]*)?:[A-Za-z][A-Za-z0-9]*\z";
        return codes.GroupBy(code => code, StringComparer.Ordinal)
            .Where(group => group.Count() > 1 || !Regex.IsMatch(group.Key, pattern))
            .Select(group => group.Key);
    }
}
