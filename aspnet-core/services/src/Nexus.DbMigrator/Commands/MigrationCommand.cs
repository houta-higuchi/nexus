using Microsoft.Extensions.Configuration;
using Nexus.DbMigrator.Seeding;
using Nexus.EntityFrameworkCore.Migration;
using Nexus.Iam.EntityFrameworkCore;
using Volo.Abp.Uow;

namespace Nexus.DbMigrator.Commands;

internal sealed class MigrationCommand
{
    private readonly IUnitOfWorkManager units;
    private readonly OfflineRecovery recoveryCommand;
    private readonly MigrationRunner<IamDbContext, InitialSeed> runner;
    private readonly IConfiguration configuration;

    public MigrationCommand(
        IUnitOfWorkManager units,
        OfflineRecovery recoveryCommand,
        MigrationRunner<IamDbContext, InitialSeed> runner,
        IConfiguration configuration)
    {
        this.units = units;
        this.recoveryCommand = recoveryCommand;
        this.runner = runner;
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
        await runner.RunAsync();
    }
}
