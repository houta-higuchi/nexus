using Xunit;

namespace Nexus.File.IntegrationTests.Cos;

public sealed class CosGuardTests
{
    public CosGuardTests()
    {
    }

    [Theory]
    [InlineData("", "nexus-files-test-1234567890", "10.0.1.2", false)]
    [InlineData("isolated-shanghai", "nexus-files-1234567890", "10.0.1.2", false)]
    [InlineData("isolated-shanghai", "nexus-backups-1234567890", "10.0.1.2", false)]
    [InlineData("isolated-shanghai", "nexus-files-test-1234567890.invalid", "10.0.1.2", false)]
    [InlineData("isolated-shanghai", "nexus-files-test-1234567890", "10.0.1.2", true)]
    [InlineData("isolated-shanghai", "nexus-files-test-1234567890", "127.0.0.1", false)]
    [InlineData("isolated-shanghai", "nexus-files-test-1234567890", "10.0.1.2,203.0.113.7", false)]
    [InlineData("isolated-shanghai", "nexus-files-test-1234567890", "", false)]
    public void Rejects_unapproved_inputs_before_dns(string gate, string bucket, string peers, bool proxy)
    {
        Assert.Throws<InvalidOperationException>(() => new CosTarget(gate, bucket, peers, proxy));
    }
}
