using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Nexus.DbMigrator.Seeding;
using Nexus.Iam.EntityFrameworkCore;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Uow;

namespace Nexus.DbMigrator.Commands;

internal sealed class MigrationCommand
{
    private readonly IUnitOfWorkManager units;
    private readonly OfflineRecovery recoveryCommand;
    private readonly IDbContextProvider<IamDbContext> contexts;
    private readonly InitialSeed seed;
    private readonly IConfiguration configuration;

    public MigrationCommand(
        IUnitOfWorkManager units,
        OfflineRecovery recoveryCommand,
        IDbContextProvider<IamDbContext> contexts,
        InitialSeed seed,
        IConfiguration configuration)
    {
        this.units = units;
        this.recoveryCommand = recoveryCommand;
        this.contexts = contexts;
        this.seed = seed;
        this.configuration = configuration;
    }

    public async Task RunAsync(string[] args)
    {
        if (args.Length != 0)
        {
            if (args is not ["recover-admin", var name] || configuration["RecoveryPassword"] is not { } password)
                throw new InvalidOperationException("Expected recover-admin <username> and RecoveryPassword.");
            using var recovery = units.Begin(isTransactional: true);
            await recoveryCommand.RunAsync(name, password);
            await recovery.CompleteAsync();
            return;
        }
        using (var migration = units.Begin(isTransactional: false))
        {
            var db = await contexts.GetDbContextAsync();
            await db.Database.MigrateAsync();
            await migration.CompleteAsync();
        }
        using var unit = units.Begin(isTransactional: true);
        await seed.SeedAsync(new DataSeedContext());
        await unit.CompleteAsync();
    }
}
