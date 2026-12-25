namespace Nexus.Iam.Authorization;

public sealed class GrantReview
{
    private readonly Guid _userId;
    private readonly string _application;
    private readonly string _module;
    private readonly long _revision;
    private readonly string _operation;
    private readonly string _reference;

    public GrantReview(Guid userId, string application, string module, long revision, string operation, string reference)
    {
        _userId = userId;
        _application = application;
        _module = module;
        _revision = revision;
        _operation = operation;
        _reference = reference;
    }

    public Guid UserId { get { return _userId; } }
    public string Application { get { return _application; } }
    public string Module { get { return _module; } }
    public long Revision { get { return _revision; } }
    public string Operation { get { return _operation; } }
    public string Reference { get { return _reference; } }

    internal string? Match(Guid userId, string application, string module, long revision, string operation) =>
        UserId == userId && Application == application && Module == module && Revision == revision &&
        Operation == operation && !string.IsNullOrWhiteSpace(Reference) ? Reference : null;
}
