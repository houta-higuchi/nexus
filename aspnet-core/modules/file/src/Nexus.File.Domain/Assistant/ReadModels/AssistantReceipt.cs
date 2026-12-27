namespace Nexus.File.Assistant;

public sealed class AssistantReceipt
{
    public Guid Id { get { return field; } private set { field = value; } }
    public Guid? VersionId { get { return field; } private set { field = value; } }
    public string Client { get { return field; } private set { field = value; } } = null!;
    public string Fingerprint { get { return field; } private set { field = value; } } = null!;
    public long ExpiresAt { get { return field; } private set { field = value; } }
    public string? Payload { get { return field; } private set { field = value; } }
    public int? Offset { get { return field; } private set { field = value; } }

    public AssistantReceipt()
    {
    }
}
