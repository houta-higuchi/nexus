using System.Text.Json;

namespace Nexus.File.Assistant;

public sealed class AssistantFileDto
{
    private readonly long expiresAt;
    private readonly JsonElement? payload;
    private readonly byte[]? bytes;
    private readonly string? fileName;

    public AssistantFileDto(long expiresAt, JsonElement? payload = null, byte[]? bytes = null, string? fileName = null)
    {
        this.expiresAt = expiresAt;
        this.payload = payload;
        this.bytes = bytes;
        this.fileName = fileName;
    }

    public long ExpiresAt { get { return expiresAt; } }
    public JsonElement? Payload { get { return payload; } }
    public byte[]? Bytes { get { return bytes; } }
    public string? FileName { get { return fileName; } }
}
