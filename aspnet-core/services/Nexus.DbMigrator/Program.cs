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

await Bootstrap.RunAsync(new ConfigurationBuilder().AddEnvironmentVariables().Build(), args);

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
    public static async Task RunAsync(IConfiguration configuration, params string[] args)
    {
        using var application = await CreateAsync(configuration);
        await application.InitializeAsync();
        using var scope = application.ServiceProvider.CreateScope();
        var services = scope.ServiceProvider;
        if (args.Length != 0)
        {
            if (args is not ["recover-admin", var name] || configuration["RecoveryPassword"] is not { } password)
                throw new InvalidOperationException("Expected recover-admin <username> and RecoveryPassword.");
            using var recovery = services.GetRequiredService<IUnitOfWorkManager>().Begin(isTransactional: true);
            await services.GetRequiredService<OfflineRecovery>().RunAsync(name, password);
            await recovery.CompleteAsync();
            await application.ShutdownAsync();
            return;
        }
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
