using Volo.Abp.Auditing;

namespace Nexus.Iam.Registration;

public sealed class ClientSecretDto
{
    private readonly string _secret;

    public ClientSecretDto(string secret)
    {
        _secret = secret;
    }

    [DisableAuditing]
    public string Secret
    {
        get { return _secret; }
    }
}
