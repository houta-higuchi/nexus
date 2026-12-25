using System.Text.Json.Serialization;
using Volo.Abp.EventBus;

namespace Nexus.Iam.Authorization;

[EventName("Nexus.Iam.PermissionChanged.v1")]
public sealed class PermissionChanged
{
    private Guid eventId;
    private string tenant;
    private string kind;
    private string objectId;
    private long version;
    private DateTimeOffset occurredAt;

    public PermissionChanged(Guid eventId, string tenant, string kind, string objectId, long version, DateTimeOffset occurredAt)
    {
        this.eventId = eventId;
        this.tenant = tenant;
        this.kind = kind;
        this.objectId = objectId;
        this.version = version;
        this.occurredAt = occurredAt;
    }

    [JsonPropertyName("eventId")]
    public Guid EventId
    {
        get { return eventId; }
        private set { eventId = value; }
    }

    [JsonPropertyName("tenant")]
    public string Tenant
    {
        get { return tenant; }
        private set { tenant = value; }
    }

    [JsonPropertyName("kind")]
    public string Kind
    {
        get { return kind; }
        private set { kind = value; }
    }

    [JsonPropertyName("objectId")]
    public string ObjectId
    {
        get { return objectId; }
        private set { objectId = value; }
    }

    [JsonPropertyName("version")]
    public long Version
    {
        get { return version; }
        private set { version = value; }
    }

    [JsonPropertyName("occurredAt")]
    public DateTimeOffset OccurredAt
    {
        get { return occurredAt; }
        private set { occurredAt = value; }
    }
}
