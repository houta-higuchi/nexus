using Xunit.Abstractions;
using Xunit.Sdk;

namespace Nexus.Iam.IntegrationTests.Fixtures;

public sealed class IsolatedAiDiscoverer : ITraitDiscoverer
{
    public IEnumerable<KeyValuePair<string, string>> GetTraits(IAttributeInfo traitAttribute)
    {
        yield return new KeyValuePair<string, string>("NexusSuite", "IsolatedAI");
    }
}
