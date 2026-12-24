using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Nexus.Observability.PostgreSql;

// 只接受有限词法子集。不尝试补齐或改写无法识别的片段。
public sealed class PostgreSqlQuery
{
    internal static readonly string[] Operations = new string[]
    {
        "SELECT", "UPDATE", "INSERT", "DELETE", "MERGE", "CALL", "OTHER"
    };
    private static readonly Regex Tokens = new Regex(
        """[ \t\r\n]+|@[a-zA-Z_][a-zA-Z_0-9]*|\$[1-9][0-9]*|"[a-zA-Z_][a-zA-Z_0-9]*"|[a-zA-Z_][a-zA-Z_0-9]*|::|<>|<=|>=|[.,()*+=<>-]""",
        RegexOptions.NonBacktracking);
    private static readonly HashSet<string> Vocabulary = new HashSet<string>(Operations, StringComparer.Ordinal)
    {
        "FROM", "AS", "WHERE", "AND", "OR", "NOT", "IS", "IN", "LIKE", "JOIN", "INNER", "LEFT", "RIGHT",
        "ON", "ORDER", "BY", "ASC", "DESC", "GROUP", "HAVING", "LIMIT", "OFFSET", "DISTINCT", "RETURNING",
        "SET", "INTO", "VALUES", "COUNT", "EXISTS", "PG_SLEEP", "(", ")", ",", ".", "=", "<", ">", "<=", ">=",
        "<>", "::", "*", "+", "-"
    };
    private readonly string operation;
    private readonly string? template;
    private readonly string? fingerprint;

    public PostgreSqlQuery(string commandText)
    {
        operation = Classify(commandText);
        if (operation == "OTHER" || commandText.Length > 4096 || commandText.Contains("--")) return;
        var shape = new List<string>();
        var normalized = new StringBuilder();
        var end = 0;
        foreach (var match in Tokens.EnumerateMatches(commandText))
        {
            if (match.Index != end) return;
            end += match.Length;
            var token = commandText.Substring(match.Index, match.Length);
            if (char.IsWhiteSpace(token[0])) continue;
            if (token[0] is '$' or '@') token = "?";
            else if (token[0] != '"') token = token.ToUpperInvariant();
            if (token is "TRUE" or "FALSE" or "NULL") return;
            // 指纹区分不同表和列，展示模板不暴露标识符。
            normalized.Append(token).Append(' ');
            shape.Add(token == "?" || Vocabulary.Contains(token) ? token : "#");
        }
        if (end != commandText.Length || shape.Count < 2 || shape[0] != operation) return;
        template = string.Join(' ', shape);
        fingerprint = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized.ToString())));
    }

    public string Operation { get { return operation; } }
    public string? Template { get { return template; } }
    public string? Fingerprint { get { return fingerprint; } }

    internal static string Classify(ReadOnlySpan<char> sql)
    {
        sql = sql.TrimStart();
        var end = 0;
        while (end < sql.Length && end < 7 && char.IsAsciiLetter(sql[end])) end++;
        foreach (var name in Operations)
            if (sql[..end].Equals(name, StringComparison.OrdinalIgnoreCase)) return name;
        return "OTHER";
    }

    internal static bool IsTemplate(object value) => value is string { Length: > 0 and <= 8192 } text &&
        text.Split(' ').All(token => token is "?" or "#" || Vocabulary.Contains(token));
}
