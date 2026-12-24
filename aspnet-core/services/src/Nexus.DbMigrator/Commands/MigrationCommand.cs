using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Nexus.DbMigrator.Seeding;
using Nexus.EntityFrameworkCore.Migration;
using Nexus.File.EntityFrameworkCore;
using Nexus.Iam.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Uow;

namespace Nexus.DbMigrator.Commands;

internal sealed class MigrationCommand
{
    private readonly IUnitOfWorkManager units;
    private readonly OfflineRecovery recoveryCommand;
    private readonly MigrationRunner<IamDbContext, InitialSeed> runner;
    private readonly IDbContextProvider<FileDbContext> fileContexts;
    private readonly IConfiguration configuration;

    public MigrationCommand(
        IUnitOfWorkManager units,
        OfflineRecovery recoveryCommand,
        MigrationRunner<IamDbContext, InitialSeed> runner,
        IDbContextProvider<FileDbContext> fileContexts,
        IConfiguration configuration)
    {
        this.units = units;
        this.recoveryCommand = recoveryCommand;
        this.runner = runner;
        this.fileContexts = fileContexts;
        this.configuration = configuration;
    }

    public async Task RunAsync(string[] args)
    {
        if (args is ["file"])
        {
            if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("File")))
                throw new InvalidOperationException("Required setting ConnectionStrings:File");
            using var migration = units.Begin(requiresNew: true, isTransactional: false);
            var database = await fileContexts.GetDbContextAsync();
            await database.Database.MigrateAsync();
            await migration.CompleteAsync();
            return;
        }

        if (args.Length != 0)
        {
            if (args is not ["recover-admin", var name] || configuration["RecoveryPassword"] is not { } password)
                throw new InvalidOperationException("Expected recover-admin <username> and RecoveryPassword.");
            using var recovery = units.Begin(isTransactional: true);
            await recoveryCommand.RunAsync(name, password);
            await recovery.CompleteAsync();
            return;
        }
        await runner.RunAsync();
    }
}
