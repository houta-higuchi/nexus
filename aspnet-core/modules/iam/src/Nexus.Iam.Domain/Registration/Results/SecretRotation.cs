namespace Nexus.Iam.Registration;

public sealed class SecretRotation
{
    private readonly string _secret;
    private readonly string _application;
    private readonly bool _enabled;

    public SecretRotation(string secret, string application, bool enabled)
    {
        _secret = secret;
        _application = application;
        _enabled = enabled;
    }

    public string Secret
    {
        get { return _secret; }
    }

    public string Application
    {
        get { return _application; }
    }

    public bool Enabled
    {
        get { return _enabled; }
    }
}
