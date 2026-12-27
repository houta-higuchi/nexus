namespace Nexus.File.Assistant;

public sealed class AssistantReceiptKey
{
    public readonly Guid Tenant;
    public readonly Guid Actor;
    public readonly string Kind;
    public readonly Guid RequestId;

    public AssistantReceiptKey(Guid tenant, Guid actor, string kind, Guid requestId)
    {
        Tenant = tenant;
        Actor = actor;
        Kind = kind;
        RequestId = requestId;
    }
}
