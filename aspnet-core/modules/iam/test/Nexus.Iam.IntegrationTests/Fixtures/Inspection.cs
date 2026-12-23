using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.TestBase.Fixtures;
using Volo.Abp.Uow;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal static class Inspection
{
    internal static Task RunAsync<TFixture>(IConfiguration settings, Func<TFixture, Task> action)
        where TFixture : class =>
        ModuleFixture.RunAsync<NexusIamIntegrationTestsModule>(async services =>
        {
            using var unit = services.GetRequiredService<IUnitOfWorkManager>().Begin(isTransactional: true);
            await action(ActivatorUtilities.CreateInstance<TFixture>(services));
            await unit.CompleteAsync();
        }, settings);
}
