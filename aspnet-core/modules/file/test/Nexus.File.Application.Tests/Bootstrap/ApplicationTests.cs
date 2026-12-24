using Microsoft.Extensions.DependencyInjection;
using Nexus.TestBase.Fixtures;
using Volo.Abp.ObjectMapping;
using Xunit;

namespace Nexus.File.Application.Tests.Bootstrap;

public sealed class ApplicationTests
{
    public ApplicationTests()
    {
    }

    [Fact]
    public Task Application_resolves_its_mapper_without_http_or_a_database() =>
        ModuleFixture.RunAsync<NexusFileApplicationTestsModule>(services =>
        {
            Assert.NotNull(services.GetRequiredService<IObjectMapper<NexusFileApplicationModule>>());
            return Task.CompletedTask;
        });
}
