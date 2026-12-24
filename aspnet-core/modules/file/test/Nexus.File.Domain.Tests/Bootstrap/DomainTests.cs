using Microsoft.Extensions.DependencyInjection;
using Nexus.TestBase.Fixtures;
using Volo.Abp.Timing;
using Xunit;

namespace Nexus.File.Domain.Tests.Bootstrap;

public sealed class DomainTests
{
    public DomainTests()
    {
    }

    [Fact]
    public Task Domain_clock_uses_utc_without_a_host() =>
        ModuleFixture.RunAsync<NexusFileDomainTestsModule>(services =>
        {
            Assert.Equal(DateTimeKind.Utc, services.GetRequiredService<IClock>().Now.Kind);
            return Task.CompletedTask;
        });
}
