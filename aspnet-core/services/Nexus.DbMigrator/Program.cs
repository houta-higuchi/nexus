using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam;
using Volo.Abp;
using Volo.Abp.Autofac;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Modularity;
using Volo.Abp.Uow;

await Bootstrap.RunAsync(new ConfigurationBuilder().AddEnvironmentVariables().Build());

[DependsOn(typeof(AbpAutofacModule), typeof(IamModule))]
public class MigrationModule : AbpModule { }

public static class Bootstrap
{
    public static Task<IAbpApplicationWithInternalServiceProvider> CreateAsync(IConfiguration configuration) =>
        AbpApplicationFactory.CreateAsync<MigrationModule>(options =>
        {
            options.UseAutofac();
            options.Services.ReplaceConfiguration(configuration);
        });
    public static async Task RunAsync(IConfiguration configuration)
    {
        using var application = await CreateAsync(configuration);
        await application.InitializeAsync();
        using var scope = application.ServiceProvider.CreateScope();
        var services = scope.ServiceProvider;
        using (var migration = services.GetRequiredService<IUnitOfWorkManager>().Begin(isTransactional: false))
        {
            var db = await services.GetRequiredService<IDbContextProvider<IamDbContext>>().GetDbContextAsync();
            await db.Database.MigrateAsync();
            await migration.CompleteAsync();
        }
        using var unit = services.GetRequiredService<IUnitOfWorkManager>().Begin(isTransactional: true);
        await services.GetRequiredService<InitialSeed>().SeedAsync(new DataSeedContext());
        await unit.CompleteAsync();
        await application.ShutdownAsync();
    }
}
