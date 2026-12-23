using Volo.Abp.Auditing;

namespace Nexus.Iam.Users;

public sealed class NewUser : UserProfile
{
    private readonly string? _password;

    public NewUser(string? userName, string? name, string? email, string? phoneNumber, string? password)
        : base(userName, name, email, phoneNumber)
    {
        _password = password;
    }

    [DisableAuditing]
    public string? Password
    {
        get { return _password; }
    }
}
