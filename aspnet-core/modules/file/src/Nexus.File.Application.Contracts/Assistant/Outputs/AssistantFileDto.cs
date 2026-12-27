namespace Nexus.File.Assistant;

public sealed class AssistantFileDto
{
    private readonly long expiresAt;
    private readonly byte[]? bytes;
    private readonly string? fileName;

    public AssistantFileDto(long expiresAt, byte[]? bytes = null, string? fileName = null)
    {
        this.expiresAt = expiresAt;
        this.bytes = bytes;
        this.fileName = fileName;
    }

    public long ExpiresAt { get { return expiresAt; } }
    public byte[]? Bytes { get { return bytes; } }
    public string? FileName { get { return fileName; } }
}
