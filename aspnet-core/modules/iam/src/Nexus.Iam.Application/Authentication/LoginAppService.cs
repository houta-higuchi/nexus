using System.Security.Claims;
using Nexus.Iam.Applications;
using Nexus.Iam.Machines;
using Nexus.Iam.Sessions;
using Nexus.Iam.Users;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Auditing;
using Volo.Abp.Identity;
using Volo.Abp.ObjectMapping;
using Volo.Abp.Security.Claims;
using User = Volo.Abp.Identity.IdentityUser;

namespace Nexus.Iam.Authentication;

[RemoteService(false)]
[DisableAuditing]
public class LoginAppService : ApplicationService, ILoginAppService
{
    private readonly LoginManager login;
    private readonly MachineManager machines;
    private readonly ClientAccessManager clients;
    private readonly SessionManager sessions;
    private readonly IdentityUserManager users;
    private readonly ICurrentPrincipalAccessor principal;
    private readonly IdentitySecurityLogManager audit;
    private readonly IObjectMapper<NexusIamApplicationModule> mapper;

    public LoginAppService(
        LoginManager login,
        MachineManager machines,
        ClientAccessManager clients,
        SessionManager sessions,
        IdentityUserManager users,
        ICurrentPrincipalAccessor principal,
        IdentitySecurityLogManager audit,
        IObjectMapper<NexusIamApplicationModule> mapper)
    {
        this.login = login;
        this.machines = machines;
        this.clients = clients;
        this.sessions = sessions;
        this.users = users;
        this.principal = principal;
        this.audit = audit;
        this.mapper = mapper;
    }

    public virtual async Task<Guid?> MachineAsync(string clientId, string application, CancellationToken ct) =>
        (await machines.ResolveAsync(clientId, application, ct))?.Identity.Id;

    public virtual async Task<LoginResultDto> LoginAsync(LoginInput input, CancellationToken ct)
    {
        var result = await login.AuthenticateAsync(input.UserName, input.Password, input.ApplicationCode,
            input.NewPassword, ct);
        if (result.Change != null)
            await audit.SaveAsync(new IdentitySecurityLogContext
            {
                Identity = "Nexus", Action = result.Change, UserName = input.UserName, ClientId = input.ApplicationCode
            });
        await RecordLoginAsync(result.User, input.UserName, result.Reason, input.ApplicationCode);

        if (result.Outcome != LoginOutcome.Success)
            return LoginResultMapper.MapUnsuccessful(result);

        var id = result.User!.Id;
        var sid = await sessions.CreateAsync(id, input.Device);
        return new LoginResultDto(LoginOutcome.Success, id, sid, null);
    }

    public virtual async Task<LoginApplicationDto?> ResolveAsync(string id, string callback, CancellationToken ct)
    {
        var target = await clients.ResolveAsync(id, callback, ct);
        return target == null ? null : mapper.Map<BusinessApplication, LoginApplicationDto>(target);
    }

    public virtual Task<bool> ClientEnabledAsync(string? id, string application, CancellationToken ct)
    {
        return clients.ClientEnabledAsync(id, application, ct);
    }

    private async Task RecordLoginAsync(User? user, string name, string action, string? application)
    {
        // Bind the attempted account only for the log write. Never use a caller's cookie as the owner.
        var identity = new ClaimsIdentity();
        if (user != null) identity.AddClaim(new Claim(AbpClaimTypes.UserId, user.Id.ToString()));
        using var subject = principal.Change(new ClaimsPrincipal(identity));
        await audit.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = "Nexus", Action = action, UserName = user?.UserName ?? name, ClientId = application
        });
    }

    public virtual async Task<AuthorizedUserDto?> FindAuthorizedAsync(string subject, string? code, CancellationToken ct, bool clientEnabled = true)
    {
        var user = await users.FindByIdAsync(subject);
        if (user == null || user.IsDeleted) return null;
        if (clientEnabled && await login.HasAccessAsync(user, code, ct))
            return new AuthorizedUserDto(user.Id, user.UserName, user.Name, UserEmail.EmailOrNull(user.Id, user.Email), user.PhoneNumber);
        if (code != null) await RecordLoginAsync(user, user.UserName, "AccessDenied", code);
        return null;
    }
}
