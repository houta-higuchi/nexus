using System.Text.Json.Serialization;

namespace Nexus.Iam;

public class ApplicationInput
{
    private readonly string _code;
    private readonly string _name;
    private readonly string _home;
    private readonly string? _icon;
    private readonly bool _enabled;

    public ApplicationInput(string code, string name, string home, string? icon, bool enabled)
    {
        _code = code;
        _name = name;
        _home = home;
        _icon = icon;
        _enabled = enabled;
    }

    public string Code
    {
        get { return _code; }
    }

    public string Name
    {
        get { return _name; }
    }

    public string Home
    {
        get { return _home; }
    }

    public string? Icon
    {
        get { return _icon; }
    }

    [JsonRequired]
    public bool Enabled
    {
        get { return _enabled; }
        init { _enabled = value; }
    }
}

public class ClientInput
{
    private readonly string _clientId;
    private readonly string _application;
    private readonly string _name;
    private readonly string _callback;
    private readonly string _logout;
    private readonly string _scope;
    private readonly bool _enabled;

    public ClientInput(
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

    [JsonRequired]
    public bool Enabled
    {
        get { return _enabled; }
        init { _enabled = value; }
    }
}
