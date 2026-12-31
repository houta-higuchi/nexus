namespace Nexus.File.Assistant;

public sealed class StatisticsItemDto
{
    public Guid FileId { get { return field; } }
    public Guid VersionId { get { return field; } }
    public int Matches { get { return field; } }

    public StatisticsItemDto(Guid fileId, Guid versionId, int matches)
    {
        FileId = fileId;
        VersionId = versionId;
        Matches = matches;
    }
}
