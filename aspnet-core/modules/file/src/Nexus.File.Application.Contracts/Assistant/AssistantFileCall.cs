using System.Text.Json;

namespace Nexus.File.Assistant;

// Only the trusted adapter can populate a single-use invocation after IAM approval.
public sealed class AssistantFileCall
{
    public readonly JsonElement Decision;
    public readonly byte[]? Content;

    public AssistantFileCall(JsonElement decision, byte[]? content)
    {
        Decision = decision;
        Content = content;
    }
}
