namespace Nexus.File.Assistant;

public sealed class StatisticsManifestDto
{
    public Guid Id { get { return field; } }
    public long Cutoff { get { return field; } }
    public long ExpiresAt { get { return field; } }
    public int Total { get { return field; } }

    public StatisticsManifestDto(Guid id, long cutoff, long expiresAt, int total)
    {
        Id = id;
        Cutoff = cutoff;
        ExpiresAt = expiresAt;
        Total = total;
    }
}
