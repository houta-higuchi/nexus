using Microsoft.AspNetCore.Identity;
using User = Volo.Abp.Identity.IdentityUser;

namespace Nexus.Iam.Authentication;

public sealed class PasswordPolicy : IPasswordValidator<User>
{
    public PasswordPolicy()
    {
    }

    private static readonly string[] Common =
    [
        "password", "p@ssw0rd", "passw0rd", "qwerty", "admin", "letmein", "welcome",
        "iloveyou", "nexus", "abc123", "1234567890", "0987654321", "abcdefghijklmnopqrstuvwxyz",
        "qwertyuiopasdfghjklzxcvbnm"
    ];

    public Task<IdentityResult> ValidateAsync(UserManager<User> manager, User user, string? password)
    {
        var value = password?.Trim().ToLowerInvariant() ?? "";
        var weak = password is not { Length: >= PasswordLimits.MinLength and <= PasswordLimits.MaxLength } || value.Length == 0 ||
            Common.Any(word => (word + word).StartsWith(value, StringComparison.Ordinal) ||
                value.StartsWith(word, StringComparison.Ordinal) && value.Skip(word.Length).All(c => !char.IsLetter(c))) ||
            Enumerable.Range(1, value.Length / 2).Any(n => value.AsSpan(n).SequenceEqual(value.AsSpan(0, value.Length - n)));
        return Task.FromResult(weak ? IdentityResult.Failed(new IdentityError { Code = "WeakPassword",
            Description = $"请使用 {PasswordLimits.MinLength}～{PasswordLimits.MaxLength} 个字符，避免常见弱密码。" }) : IdentityResult.Success);
    }
}
