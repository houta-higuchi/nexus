namespace Nexus.Iam;

public sealed class AuditRow
{
    private readonly Guid _id;
    private readonly DateTime _time;
    private readonly Guid? _actorId;
    private readonly string? _actor;
    private readonly string? _target;
    private readonly string? _application;
    private readonly string? _ip;
    private readonly string _device;
    private readonly string? _action;
    private readonly string _result;
    private readonly string? _requestId;

    public AuditRow(
        Guid id,
        DateTime time,
        Guid? actorId,
        string? actor,
        string? target,
        string? application,
        string? ip,
        string device,
        string? action,
        string result,
        string? requestId)
    {
        _id = id;
        _time = time;
        _actorId = actorId;
        _actor = actor;
        _target = target;
        _application = application;
        _ip = ip;
        _device = device;
        _action = action;
        _result = result;
        _requestId = requestId;
    }

    public Guid Id
    {
        get { return _id; }
    }

    public DateTime Time
    {
        get { return _time; }
    }

    public Guid? ActorId
    {
        get { return _actorId; }
    }

    public string? Actor
    {
        get { return _actor; }
    }

    public string? Target
    {
        get { return _target; }
    }

    public string? Application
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

    public string? Action
    {
        get { return _action; }
    }

    public string Result
    {
        get { return _result; }
    }

    public string? RequestId
    {
        get { return _requestId; }
    }
}

public sealed class RecentLogin
{
    private readonly DateTime _time;
    private readonly string _application;
    private readonly string? _ip;
    private readonly string _device;
    private readonly string _result;

    public RecentLogin(DateTime time, string application, string? ip, string device, string result)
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
