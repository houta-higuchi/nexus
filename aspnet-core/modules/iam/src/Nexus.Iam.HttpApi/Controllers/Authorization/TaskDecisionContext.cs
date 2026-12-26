namespace Nexus.Iam.HttpApi.Authorization;

internal sealed class TaskDecisionContext
{
    private readonly string _application;
    private readonly string _api;
    private readonly string _operation;
    private readonly string _stage;
    private readonly string _revision;

    public TaskDecisionContext(string application, string api, string operation, string stage, string revision)
    {
        _application = application;
        _api = api;
        _operation = operation;
        _stage = stage;
        _revision = revision;
    }

    public string Application { get { return _application; } }
    public string Api { get { return _api; } }
    public string Operation { get { return _operation; } }
    public string Stage { get { return _stage; } }
    public string Revision { get { return _revision; } }
}
