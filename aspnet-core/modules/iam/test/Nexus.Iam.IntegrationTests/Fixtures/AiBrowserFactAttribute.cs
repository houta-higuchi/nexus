using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

public sealed class AiBrowserFactAttribute : FactAttribute
{
    public AiBrowserFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("NEXUS_BROWSER") != "1" ||
            Environment.GetEnvironmentVariable("NEXUS_AI_BROWSER") != "1")
            Skip = "需构建 AI 服务与前端，设置 NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1";
    }
}
