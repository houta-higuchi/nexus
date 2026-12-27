using System.Text.Json.Serialization;

namespace Nexus.File.Assistant;

public sealed class StatisticsPageDto
{
    public Guid Id { get { return field; } }
    public int Offset { get { return field; } }
    public StatisticsItemDto[] Items { get { return field; } }
    public bool End { get { return field; } }
    [JsonIgnore]
    public long DeliveryDeadline { get { return field; } }

    public StatisticsPageDto(Guid id, int offset, StatisticsItemDto[] items, bool end, long deliveryDeadline)
    {
        Id = id;
        Offset = offset;
        Items = items;
        End = end;
        DeliveryDeadline = deliveryDeadline;
    }
}
