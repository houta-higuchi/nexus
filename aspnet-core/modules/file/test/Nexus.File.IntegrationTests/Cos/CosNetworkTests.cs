using Xunit;

namespace Nexus.File.IntegrationTests.Cos;

public sealed class CosNetworkTests
{
    public CosNetworkTests()
    {
    }

    [Fact]
    public void Requires_an_actual_request_on_an_approved_connection()
    {
        var target = new CosTarget("isolated-shanghai", "nexus-files-test-1234567890", "10.0.1.2", false);
        using var network = new CosNetwork(target);
        Assert.Throws<InvalidOperationException>(network.Evidence);
    }
}
