using Microsoft.Extensions.DependencyInjection;
using Nexus.BackgroundWorkers.Configuration;
using Nexus.BackgroundWorkers.Tests.Scheduling;
using Nexus.TestBase;
using Volo.Abp.Modularity;

namespace Nexus.BackgroundWorkers.Tests;

[DependsOn(typeof(NexusBackgroundWorkersModule), typeof(NexusTestBaseModule))]
public class NexusBackgroundWorkersTestsModule : AbpModule
{
    public NexusBackgroundWorkersTestsModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddFakeLogging();
        context.Services.AddSingleton<JobRuns>();
        context.Services.AddNexusPeriodicWorker<ProbeJob>();
    }
}
