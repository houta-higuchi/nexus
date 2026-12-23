namespace Nexus.Iam.Auditing;

public sealed class RecentLoginDto
{
    private readonly DateTime _time;
    private readonly string _application;
    private readonly string? _ip;
    private readonly string _device;
    private readonly string _result;

    public RecentLoginDto(DateTime time, string application, string? ip, string device, string result)
    {
        _time = time;
        _application = application;
        _ip = ip;
        _device = device;
        _result = result;
    }

    public DateTime Time
    {
        get { return _time; }
    }

    public string Application
    {
        get { return _application; }
    }

    public string? Ip
    {
        get { return _ip; }
    }

    public string Device
    {
        get { return _device; }
    }

    public string Result
    {
        get { return _result; }
    }
}
