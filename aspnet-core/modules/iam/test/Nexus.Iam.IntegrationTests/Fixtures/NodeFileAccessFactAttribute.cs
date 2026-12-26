using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

public sealed class NodeFileAccessFactAttribute : FactAttribute
{
    public NodeFileAccessFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("NEXUS_NODE_FILE_ACCESS") != "1")
            Skip = "需构建 @nexus/file-access 并设置 NEXUS_NODE_FILE_ACCESS=1";
    }
}
