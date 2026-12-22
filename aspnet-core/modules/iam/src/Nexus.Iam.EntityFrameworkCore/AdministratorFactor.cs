using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;
using User = Volo.Abp.Identity.IdentityUser;

namespace Nexus.Iam;

public sealed class AdministratorFactor(IdentityUserManager users, IUserStore<User> store,
    SessionService sessions, IdentitySecurityLogManager audit) : ITransientDependency
{
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private async Task ReplaceCodesAsync(User user, IEnumerable<string> hashes)
    {
        await ((IUserTwoFactorRecoveryCodeStore<User>)store).ReplaceCodesAsync(user, hashes, CancellationToken.None);
        (await users.UpdateAsync(user)).CheckErrors();
    }

    public async Task ResetAsync(User user, CancellationToken ct = default)
    {
        await sessions.RevokeAsync(user.Id, ct: ct);
        (await users.SetTwoFactorEnabledAsync(user, false)).CheckErrors();
        (await users.ResetAuthenticatorKeyAsync(user)).CheckErrors();
        await ReplaceCodesAsync(user, []);
    }

    public async Task<(LoginChallenge? Challenge, string? Recovery)> VerifyAsync(
        User user, string? otp, bool changed, string? application, CancellationToken ct)
    {
        Task Audit(string action) => audit.SaveAsync(new IdentitySecurityLogContext
            { Identity = "Nexus", Action = action, UserName = user.UserName, ClientId = application });

        if (user.TwoFactorEnabled && otp is { Length: 32 } &&
            (await users.RedeemTwoFactorRecoveryCodeAsync(user, Hash(otp))).Succeeded)
        {
            await ResetAsync(user, ct);
            await Audit("TotpRecovered");
            return (new("enroll", await users.GetAuthenticatorKeyAsync(user), Changed: changed), null);
        }
        if (otp is { Length: 6 } && otp.All(char.IsAsciiDigit) && await users.GetAuthenticatorKeyAsync(user) != null &&
            await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, otp))
        {
            if (user.TwoFactorEnabled) return (null, null);
            await sessions.RevokeAsync(user.Id, ct: ct);
            (await users.SetTwoFactorEnabledAsync(user, true)).CheckErrors();
            var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            await ReplaceCodesAsync(user, [Hash(code)]);
            await Audit("TotpEnrolled");
            return (null, code);
        }
        if (user.TwoFactorEnabled) return (new("verify", Invalid: otp != null, Changed: changed), null);
        if (await users.GetAuthenticatorKeyAsync(user) == null)
            (await users.ResetAuthenticatorKeyAsync(user)).CheckErrors();
        return (new("enroll", await users.GetAuthenticatorKeyAsync(user), otp != null, changed), null);
    }
}
