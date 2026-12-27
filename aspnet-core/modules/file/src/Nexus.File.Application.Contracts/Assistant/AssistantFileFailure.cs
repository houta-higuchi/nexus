using Volo.Abp;

namespace Nexus.File.Assistant;

public sealed class AssistantFileFailure : BusinessException
{
    public readonly int Status;

    public AssistantFileFailure(int status) : base("Nexus.File:AssistantDenied")
    {
        Status = status;
    }
}
