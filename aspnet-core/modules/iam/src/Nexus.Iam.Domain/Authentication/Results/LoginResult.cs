using Volo.Abp.Identity;

namespace Nexus.Iam.Authentication;

public sealed class LoginResult
{
    private readonly IdentityUser? _user;
    private readonly string _reason;
    private readonly string? _change;
    private readonly bool _invalidPasswordChange;

    public LoginResult(IdentityUser? user, string reason, string? change, bool invalidPasswordChange)
    {
        _user = user;
        _reason = reason;
        _change = change;
        _invalidPasswordChange = invalidPasswordChange;
    }

    public IdentityUser? User
    {
        get { return _user; }
    }

    public string Reason
    {
        get { return _reason; }
    }

    public string? Change
    {
        get { return _change; }
    }

    public bool InvalidPasswordChange
    {
        get { return _invalidPasswordChange; }
    }

    public LoginOutcome Outcome
    {
        get
        {
            return Reason switch
            {
                "Success" => LoginOutcome.Success,
                "AdditionalSteps" => LoginOutcome.Challenge,
                "AccessDenied" => LoginOutcome.AccessDenied,
                _ => LoginOutcome.InvalidCredentials
            };
        }
    }
}
