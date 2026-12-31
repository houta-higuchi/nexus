using Xunit;
using Xunit.Sdk;

namespace Nexus.Iam.IntegrationTests.Fixtures;

[TraitDiscoverer("Nexus.Iam.IntegrationTests.Fixtures.IsolatedAiDiscoverer", "Nexus.Iam.IntegrationTests")]
public sealed class NodeFileAccessFactAttribute : FactAttribute, ITraitAttribute
{
    public NodeFileAccessFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("NEXUS_NODE_FILE_ACCESS") != "1")
            Skip = "需构建 @nexus/file-access 并设置 NEXUS_NODE_FILE_ACCESS=1";
    }
}
