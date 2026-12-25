using Nexus.Iam.Machines;
using Xunit;

namespace Nexus.Iam.Domain.Tests.Machines;

public sealed class FactorySourceTests
{
    public FactorySourceTests()
    {
    }

    [Fact]
    public void A_gateway_can_report_only_device_sources_in_its_bound_factory()
    {
        var first = Guid.NewGuid();
        var gateway = new MachineIdentity(Guid.NewGuid(), "gateway", "IAM", "一厂", "factoryGateway", first);
        Assert.True(gateway.AllowsReport(first, "sensor-1"));
        Assert.False(gateway.AllowsReport(Guid.NewGuid(), "sensor-1"));
        Assert.False(gateway.AllowsReport(first, ""));
        Assert.False(gateway.AllowsReport(first, "source\naudit"));
        var legacy = new MachineIdentity(Guid.NewGuid(), "legacy", "IAM", "存量", "factoryGateway");
        Assert.False(legacy.AllowsReport(first, "sensor-1"));
    }

    [Fact]
    public void An_independent_device_cannot_report_as_another_device_in_the_same_factory()
    {
        var first = Guid.NewGuid();
        var device = new MachineIdentity(Guid.NewGuid(), "sensor-1", "IAM", "一号机", "device", first);
        Assert.True(device.AllowsReport(first, "sensor-1"));
        Assert.False(device.AllowsReport(first, "sensor-2"));
        Assert.False(device.AllowsReport(Guid.NewGuid(), "sensor-1"));
        var service = new MachineIdentity(Guid.NewGuid(), "sensor-1", "IAM", "同步", "service");
        Assert.False(service.AllowsReport(first, "sensor-1"));
    }
}
