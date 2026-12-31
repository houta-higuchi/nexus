using Microsoft.EntityFrameworkCore;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Uow;

namespace Nexus.EntityFrameworkCore.Migration;

public sealed class MigrationRunner<TContext, TSeed>
    where TContext : AbpDbContext<TContext>
    where TSeed : IDataSeedContributor
{
    private readonly IUnitOfWorkManager _units;
    private readonly IDbContextProvider<TContext> _contexts;
    private readonly TSeed _seed;

    public MigrationRunner(IUnitOfWorkManager units, IDbContextProvider<TContext> contexts, TSeed seed)
    {
        _units = units;
        _contexts = contexts;
        _seed = seed;
    }

    public async Task RunSchemaAsync(CancellationToken cancellationToken = default)
    {
        using var migration = _units.Begin(requiresNew: true, isTransactional: false);
        var db = await _contexts.GetDbContextAsync();
        await db.Database.MigrateAsync(cancellationToken);
        await migration.CompleteAsync(cancellationToken);
    }

    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        await RunSchemaAsync(cancellationToken);
        using var unit = _units.Begin(requiresNew: true, isTransactional: true);
        await _seed.SeedAsync(new DataSeedContext());
        await unit.CompleteAsync(cancellationToken);
    }
}
