namespace Nexus.Iam.Applications;

public sealed class BusinessApplication : IEquatable<BusinessApplication>
{
    private string _code;
    private string _name;
    private string _home;
    private bool _enabled;
    private string? _icon;

    public BusinessApplication(string code, string name, string home, bool enabled, string? icon = null)
    {
        _code = code;
        _name = name;
        _home = home;
        _enabled = enabled;
        _icon = icon;
    }

    public string Code
    {
        get { return _code; }
        private set { _code = value; }
    }

    public string Name
    {
        get { return _name; }
        private set { _name = value; }
    }

    public string Home
    {
        get { return _home; }
        private set { _home = value; }
    }

    public bool Enabled
    {
        get { return _enabled; }
        private set { _enabled = value; }
    }

    public string? Icon
    {
        get { return _icon; }
        private set { _icon = value; }
    }

    public bool Equals(BusinessApplication? other)
    {
        return other != null && Code == other.Code && Name == other.Name && Home == other.Home &&
            Enabled == other.Enabled && Icon == other.Icon;
    }

    public override bool Equals(object? obj)
    {
        return Equals(obj as BusinessApplication);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(Code, Name, Home, Enabled, Icon);
    }
}
