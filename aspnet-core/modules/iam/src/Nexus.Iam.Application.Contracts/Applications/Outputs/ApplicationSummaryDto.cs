namespace Nexus.Iam.Applications;

public sealed class ApplicationSummaryDto
{
    private readonly string _code;
    private readonly string _name;
    private readonly string _home;
    private readonly string? _icon;
    private readonly bool _enabled;

    public ApplicationSummaryDto(string code, string name, string home, string? icon, bool enabled)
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

    public bool Enabled
    {
        get { return _enabled; }
    }
}
