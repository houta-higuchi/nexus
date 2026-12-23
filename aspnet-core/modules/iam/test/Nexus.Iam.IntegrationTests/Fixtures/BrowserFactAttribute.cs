using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

public sealed class BrowserFactAttribute : FactAttribute
{
    public BrowserFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("NEXUS_BROWSER") != "1")
            Skip = "需构建前端并设置 NEXUS_BROWSER=1";
    }
}
