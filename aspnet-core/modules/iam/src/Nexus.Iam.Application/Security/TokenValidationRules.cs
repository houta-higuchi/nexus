namespace Nexus.Iam.Security;

public sealed class TokenValidationContext
{
    public bool UserExists { get; set; }

    public bool UserEnabled { get; set; }

    public int UserTokenVersion { get; set; }

    public int TokenVersion { get; set; }

    public string? Jti { get; set; }

    public IReadOnlyCollection<string>? RevokedJtiHashes { get; set; }
}

public static class TokenValidationRules
{
    public static ValidationResult Validate(TokenValidationContext? context)
    {
        if (context is null)
        {
            return ValidationResult.Fail("令牌校验上下文缺失。");
        }

        if (!context.UserExists)
        {
            return ValidationResult.Fail("用户不存在。");
        }

        if (!context.UserEnabled)
        {
            return ValidationResult.Fail("用户已禁用。");
        }

        if (context.TokenVersion != context.UserTokenVersion)
        {
            return ValidationResult.Fail("令牌版本已失效。");
        }

        if (string.IsNullOrWhiteSpace(context.Jti))
        {
            return ValidationResult.Fail("缺少令牌标识。");
        }

        var jtiHash = CryptoHelpers.Sha256Hex(context.Jti!);
        if (context.RevokedJtiHashes is not null
            && context.RevokedJtiHashes.Contains(jtiHash, StringComparer.Ordinal))
        {
            return ValidationResult.Fail("令牌已撤销。");
        }

        return ValidationResult.Success;
    }
}
