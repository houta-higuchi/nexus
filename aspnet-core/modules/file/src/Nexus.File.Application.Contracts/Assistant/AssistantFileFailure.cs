using Volo.Abp;

namespace Nexus.File.Assistant;

public sealed class AssistantFileFailure : BusinessException
{
    public AssistantFileFailure(string code) : base(code)
    {
    }
}
