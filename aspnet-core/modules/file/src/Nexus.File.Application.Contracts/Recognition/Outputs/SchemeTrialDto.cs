namespace Nexus.File.Recognition;

public sealed class SchemeTrialDto
{
    private readonly Guid _trialId;
    private readonly SchemePreviewDto _preview;
    private readonly IReadOnlyDictionary<Guid, long> _definitionRevisions;
    private readonly int _candidateCount;
    private readonly int _rejectedCount;

    public SchemeTrialDto(
        Guid trialId,
        SchemePreviewDto preview,
        IReadOnlyDictionary<Guid, long> definitionRevisions,
        int candidateCount,
        int rejectedCount)
    {
        _trialId = trialId;
        _preview = preview;
        _definitionRevisions = definitionRevisions;
        _candidateCount = candidateCount;
        _rejectedCount = rejectedCount;
    }

    public Guid TrialId
    {
        get { return _trialId; }
    }

    public SchemePreviewDto Preview
    {
        get { return _preview; }
    }

    public IReadOnlyDictionary<Guid, long> DefinitionRevisions
    {
        get { return _definitionRevisions; }
    }

    public int CandidateCount
    {
        get { return _candidateCount; }
    }

    public int RejectedCount
    {
        get { return _rejectedCount; }
    }
}
