namespace Nexus.File.Recognition;

public sealed class SchemeVersionDto
{
    private readonly Guid _versionId;
    private readonly SchemeDraftDto _draft;
    private readonly IReadOnlyList<TagProfileDto> _profiles;

    public SchemeVersionDto(
        Guid versionId,
        SchemeDraftDto draft,
        IReadOnlyList<TagProfileDto> profiles)
    {
        _versionId = versionId;
        _draft = draft;
        _profiles = profiles;
    }

    public Guid VersionId
    {
        get { return _versionId; }
    }

    public SchemeDraftDto Draft
    {
        get { return _draft; }
    }

    public IReadOnlyList<TagProfileDto> Profiles
    {
        get { return _profiles; }
    }
}
