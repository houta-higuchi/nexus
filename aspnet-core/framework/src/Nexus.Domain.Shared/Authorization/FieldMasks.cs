using System.Globalization;

namespace Nexus.Domain.Shared.Authorization;

public static class FieldMasks
{
    public static IReadOnlyList<string> Names
    {
        get { return ["Phone", "Email", "IdCard", "BankCard", "Name", "Fixed"]; }
    }

    public static string Apply(string mask, string value)
    {
        switch (mask)
        {
            case "Phone" when value.Length == 11 && value.All(char.IsAsciiDigit):
                return value[..3] + "****" + value[^4..];
            case "Email" when value.IndexOf('@') is var at && at > 1 && at == value.LastIndexOf('@') &&
                at < value.Length - 1 && char.IsAsciiLetterOrDigit(value[0]) && !value.Any(char.IsWhiteSpace):
                return value[..1] + "***" + value[at..];
            case "IdCard" when value.Length == 18 && value[..17].All(char.IsAsciiDigit) &&
                (char.IsAsciiDigit(value[^1]) || value[^1] is 'x' or 'X'):
                return value[..3] + "***********" + value[^4..];
            case "BankCard" when value.Length is >= 12 and <= 19 && value.All(char.IsAsciiDigit):
                return "****" + value[^4..];
            case "Name":
                var parts = StringInfo.ParseCombiningCharacters(value);
                return parts.Length > 1 ? value[..parts[1]] + new string('*', parts.Length - 1) : "****";
            case "Phone" or "Email" or "IdCard" or "BankCard" or "Fixed":
                return "****";
            default:
                throw new ArgumentException("未登记的掩码", nameof(mask));
        }
    }
}
