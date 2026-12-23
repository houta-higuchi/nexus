namespace Nexus.Iam.Registration;

public sealed class ClientRegistration
{
    private readonly string _clientId;
    private readonly string _application;
    private readonly string _name;
    private readonly string _callback;
    private readonly string _logout;
    private readonly string _scope;
    private readonly bool _enabled;

    public ClientRegistration(
        string clientId,
        string application,
        string name,
        string callback,
        string logout,
        string scope,
        bool enabled)
    {
        _clientId = clientId;
        _application = application;
        _name = name;
        _callback = callback;
        _logout = logout;
        _scope = scope;
        _enabled = enabled;
    }

    public string ClientId
    {
        get { return _clientId; }
    }

    public string Application
    {
        get { return _application; }
    }

    public string Name
    {
        get { return _name; }
    }

    public string Callback
    {
        get { return _callback; }
    }

    public string Logout
    {
        get { return _logout; }
    }

    public string Scope
    {
        get { return _scope; }
    }

    public bool Enabled
    {
        get { return _enabled; }
    }
}
