using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Nexus.Iam.Explanations;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ExplainPermissionInput
{
    private readonly Guid _subject;
    private readonly string _application;
    private readonly string _api;
    private readonly string _operation;
    private readonly Guid? _organization;
    private readonly string? _resource;
    private readonly string? _record;
    private readonly string? _candidateRevision;
    private readonly DateTimeOffset? _at;

    public ExplainPermissionInput(Guid subject, string application, string api, string operation,
        Guid? organization, string? resource, string? record, string? candidateRevision = null, DateTimeOffset? at = null)
    {
        _subject = subject;
        _application = application;
        _api = api;
        _operation = operation;
        _organization = organization;
        _resource = resource;
        _record = record;
        _candidateRevision = candidateRevision;
        _at = at;
    }

    public Guid Subject { get { return _subject; } }
    [Required]
    public string Application { get { return _application; } }
    [Required]
    public string Api { get { return _api; } }
    [Required]
    public string Operation { get { return _operation; } }
    public Guid? Organization { get { return _organization; } }
    public string? Resource { get { return _resource; } }
    [MaxLength(256)]
    public string? Record { get { return _record; } }
    public string? CandidateRevision { get { return _candidateRevision; } }
    public DateTimeOffset? At { get { return _at; } }
}
