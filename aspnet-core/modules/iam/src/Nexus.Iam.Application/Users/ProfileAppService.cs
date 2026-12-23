using Nexus.Iam.Authorization;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Auditing;
using Volo.Abp.Identity;

namespace Nexus.Iam.Users;

[RemoteService(false)]
[DisableAuditing]
public class ProfileAppService : ApplicationService, IProfileAppService
{
    private readonly IAdminAccess authorization;
    private readonly UserAccountManager accounts;
    private readonly IdentityUserManager users;
    private readonly IdentitySecurityLogManager audit;

    public ProfileAppService(
        IAdminAccess authorization,
        UserAccountManager accounts,
        IdentityUserManager users,
        IdentitySecurityLogManager audit)
    {
        this.authorization = authorization;
        this.accounts = accounts;
        this.users = users;
        this.audit = audit;
    }

    public virtual async Task<UserResult> SaveOwnAsync(Guid owner, UpdateProfileInput input, CancellationToken ct)
    {
        authorization.RequireOwner(owner);
        var user = await users.FindByIdAsync(owner.ToString());
        if (user == null || user.IsDeleted) return UserResult.Missing;
        var change = await accounts.SaveAsync(owner, user.UserName, input.Name, input.Email, input.PhoneNumber, null, ct);
        if (change.Result == UserResult.Saved) await RecordAsync(user.UserName, "ProfileUpdated");
        return change.Result;
    }

    public virtual async Task<bool> ChangeOwnPasswordAsync(Guid owner, Guid sid, ChangeOwnPasswordInput input, CancellationToken ct)
    {
        authorization.RequireOwner(owner);
        var user = await users.FindByIdAsync(owner.ToString());
        if (user == null || user.IsDeleted ||
            !await accounts.ChangeOwnPasswordAsync(user, sid, input.Password, input.NewPassword, ct)) return false;
        await RecordAsync(user.UserName, "PasswordChanged");
        return true;
    }

    private Task RecordAsync(string name, string action)
    {
        return audit.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = "Nexus", ClientId = "SSO", Action = action, UserName = name
        });
    }
}
