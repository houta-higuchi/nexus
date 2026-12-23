using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Services;
using Nexus.Application.Tests.Labels;
using Nexus.EntityFrameworkCore.PostgreSql;
using Nexus.EntityFrameworkCore.Registration;
using Nexus.TestBase;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Modularity;

namespace Nexus.Application.Tests;

[DependsOn(typeof(NexusApplicationModule), typeof(NexusTestBaseModule),
    typeof(NexusEntityFrameworkCorePostgreSqlModule))]
public class NexusApplicationTestsModule : AbpModule
{
    public NexusApplicationTestsModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddMapperlyObjectMapper<NexusApplicationTestsModule>();
        context.Services.AddNexusDbContext<LabelDbContext>();
        context.Services.AddSingleton<HashSet<NexusOperation>>();
        var commands = new List<string>();
        context.Services.AddSingleton(commands);
        Configure<AbpDbContextOptions>(options => options.PreConfigure<LabelDbContext>(database =>
            database.DbContextOptions.LogTo(commands.Add, [RelationalEventId.CommandExecuted])));
    }
}
