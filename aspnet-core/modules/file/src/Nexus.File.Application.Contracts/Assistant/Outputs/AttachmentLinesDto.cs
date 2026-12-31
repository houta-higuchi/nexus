using System.Text.Json.Serialization;

namespace Nexus.File.Assistant;

public sealed class AttachmentLinesDto
{
    public string[] Lines { get { return field; } }
    [JsonIgnore]
    public long DeliveryDeadline { get { return field; } }

    public AttachmentLinesDto(string[] lines, long deliveryDeadline)
    {
        Lines = lines;
        DeliveryDeadline = deliveryDeadline;
    }
}
