using Nexus.File.Errors;
using Nexus.File.Assistant;

namespace Nexus.File.HttpApi;

internal sealed class AssistantFileRequest : IAssistantFileRequest
{
    private readonly IHttpContextAccessor accessor;

    public AssistantFileRequest(IHttpContextAccessor accessor)
    {
        this.accessor = accessor;
    }

    public AssistantFileCall Require(string operation)
    {
        if (accessor.HttpContext is not { } context ||
            !context.Items.Remove(typeof(AssistantFileRequest), out var entry) || entry is not AssistantFileCall call ||
            call.Decision.GetProperty("entry").GetProperty("operation").GetString() != operation)
            throw new AssistantFileFailure(AssistantFileErrorCodes.Operation);
        return call;
    }
}
