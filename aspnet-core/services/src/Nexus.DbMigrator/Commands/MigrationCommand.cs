using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Nexus.DbMigrator.Seeding;
using Nexus.EntityFrameworkCore.Migration;
using Nexus.File.EntityFrameworkCore;
using Nexus.Iam.Authorization;
using Nexus.Iam.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Uow;

namespace Nexus.DbMigrator.Commands;

internal sealed class MigrationCommand
{
    private readonly IUnitOfWorkManager units;
    private readonly IamMigration migration;
    private readonly GrantComparison comparison;
    private readonly OfflineRecovery recoveryCommand;
    private readonly MigrationRunner<IamDbContext, InitialSeed> runner;
    private readonly IDbContextProvider<FileDbContext> fileContexts;
    private readonly IConfiguration configuration;

    public MigrationCommand(
        IUnitOfWorkManager units,
        IamMigration migration,
        GrantComparison comparison,
        OfflineRecovery recoveryCommand,
        MigrationRunner<IamDbContext, InitialSeed> runner,
        IDbContextProvider<FileDbContext> fileContexts,
        IConfiguration configuration)
    {
        this.units = units;
        this.migration = migration;
        this.comparison = comparison;
        this.recoveryCommand = recoveryCommand;
        this.runner = runner;
        this.fileContexts = fileContexts;
        this.configuration = configuration;
    }

    public async Task RunAsync(string[] args)
    {
        if (args is ["migrate-iam", ..])
        {
            if (configuration["DOTNET_ENVIRONMENT"] != "Testing" ||
                string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")))
                throw new InvalidOperationException("IAM migration requires Testing and an isolated IAM database.");
            if (args.Length is not (4 or 5) || args is not [_, var step, var batch, var baseline, ..])
                throw new ArgumentException("Expected migrate-iam <stage|switch|rollback> <module> <catalog-revision> [reviews.json].");
            GrantReview[] reviews = [];
            if (args.Length == 5)
            {
                await using var file = System.IO.File.OpenRead(args[4]);
                reviews = await JsonSerializer.DeserializeAsync<GrantReview[]>(file, JsonSerializerOptions.Web)
                    ?? throw new ArgumentException("Expected an IAM review array.");
            }
            using var transaction = units.Begin(isTransactional: true);
            await migration.RunAsync(step, batch, baseline, reviews, CancellationToken.None);
            await transaction.CompleteAsync();
            return;
        }
        if (args is ["compare-grants", ..])
        {
            if (configuration["DOTNET_ENVIRONMENT"] != "Testing" ||
                string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")))
                throw new InvalidOperationException("Grant comparison requires Testing and an isolated IAM database.");
            if (args.Length is not (6 or 7) || args is not [_, var subject, var application, var module, var version, var output, ..] ||
                !Guid.TryParse(subject, out var userId) || !long.TryParse(version, out var revision) || revision <= 0)
                throw new ArgumentException("Expected compare-grants <user-id> <IAM|File> <module> <revision> <new-file> [review.json].");

            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                WriteIndented = true, Converters = { new JsonStringEnumConverter() }
            };
            GrantReview? review = null;
            if (args.Length == 7)
            {
                await using var evidence = System.IO.File.OpenRead(args[6]);
                review = await JsonSerializer.DeserializeAsync<GrantReview>(evidence, options);
            }
            var report = await comparison.CompareAsync(userId, application, module, revision, CancellationToken.None, review);
            await using var stream = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await JsonSerializer.SerializeAsync(stream, report, options);
            return;
        }
        if (args is ["iam-schema"])
        {
            if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")))
                throw new InvalidOperationException("Required setting ConnectionStrings:Default");
            await runner.RunSchemaAsync();
            return;
        }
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
