using Nexus.File.Errors;
using System.Text.Json;

namespace Nexus.File.Assistant;

public sealed class StatisticsPageInput
{
    public Guid Id { get { return field; } }
    public int Offset { get { return field; } }

    public StatisticsPageInput(Guid id, int offset)
    {
        Id = id;
        Offset = offset;
    }

    public void Require(JsonElement call)
    {
        if (Id == Guid.Empty || Offset is < 0 or > 10000 || call.GetProperty("id").GetGuid() != Id ||
            call.GetProperty("offset").GetInt32() != Offset)
            throw new AssistantFileFailure(AssistantFileErrorCodes.Request);
    }
}
