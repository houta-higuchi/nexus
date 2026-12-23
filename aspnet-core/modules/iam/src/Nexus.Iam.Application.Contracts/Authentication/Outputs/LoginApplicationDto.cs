namespace Nexus.Iam.Authentication;

public sealed class LoginApplicationDto
{
    private readonly string _code;
    private readonly string _name;
    private readonly string? _icon;
    private readonly bool _enabled;

    public LoginApplicationDto(string code, string name, string? icon, bool enabled)
    {
        _code = code;
        _name = name;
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

    public string? Icon
    {
        get { return _icon; }
    }

    public bool Enabled
    {
        get { return _enabled; }
    }
}
