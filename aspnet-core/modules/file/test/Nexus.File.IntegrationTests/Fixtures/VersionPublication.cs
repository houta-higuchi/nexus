using Microsoft.Extensions.DependencyInjection;
using Nexus.File.Files;
using Nexus.File.Directories;
using Volo.Abp.Domain.Repositories;
using Nexus.File.VersionGrants;
using Volo.Abp.Uow;

namespace Nexus.File.IntegrationTests.Fixtures;

// Transfer allows new files only. Publish the distinct, pre-uploaded sample as a later
// revision in the isolated File fixture without opening the ordinary upload route.
internal static class VersionPublication
{
    internal static async Task<Guid> AppendAsync(IServiceScope scope, Guid fileId, int number, Guid sample)
    {
        using (scope)
        {
            var services = scope.ServiceProvider;
            using var unit = services.GetRequiredService<IUnitOfWorkManager>().Begin(isTransactional: true);
            var versions = services.GetRequiredService<VersionManager>();
            var target = await versions.RequireFileAsync(fileId, default);
            var source = await versions.RequireFileAsync(sample, default);
            var current = await versions.RequireVersionAsync(source, source.CurrentVersionId, default);
            await services.GetRequiredService<IBlobRepository>().RequireReferenceAsync(current.BlobId, default);
            var revision = await versions.AppendAsync(target, number, current.BlobId,
                current.OriginalFileName, current.ContentType, null, default);
            await unit.CompleteAsync();
            return revision.Id;
        }
    }

    // Create actual manual sources in the isolated File database. The transfer gateway
    // intentionally provides no directory management operations to the CSV publisher.
    internal static async Task LinkDirectoriesAsync(IServiceScope scope, Guid[] directories, Guid shared, Guid? other = null)
    {
        using (scope)
        {
            var services = scope.ServiceProvider;
            using var unit = services.GetRequiredService<IUnitOfWorkManager>().Begin(isTransactional: true);
            var tree = services.GetRequiredService<IRepository<VirtualDirectory, Guid>>();
            foreach (var id in directories)
                await tree.InsertAsync(new VirtualDirectory(id, null, id.ToString()), autoSave: true);
            var locations = services.GetRequiredService<IFileDirectoryRepository>();
            await locations.SetSourceAsync(shared, directories[0], null, true, default);
            await locations.SetSourceAsync(shared, directories[1], null, true, default);
            if (other.HasValue) await locations.SetSourceAsync(other.Value, directories[1], null, true, default);
            await unit.CompleteAsync();
        }
    }

    // Seed an approved second page in File itself. All observations go through HTTP.
    internal static async Task CopyPageAsync(IServiceScope scope, Guid sample, Guid role, string purpose = "index")
    {
        using (scope)
        {
            var services = scope.ServiceProvider;
            using var unit = services.GetRequiredService<IUnitOfWorkManager>().Begin(isTransactional: true);
            var versions = services.GetRequiredService<VersionManager>();
            var grants = services.GetRequiredService<IVersionGrantRepository>();
            var actor = Guid.NewGuid();
            for (var i = 0; i < 100; i++)
            {
                var copy = await versions.CopyAsync(sample, default);
                await grants.GrantAsync(new VersionGrant(Guid.NewGuid(), copy.Id, copy.CurrentVersionId,
                    role, null, purpose, actor, DateTime.UtcNow), default);
                if (purpose == "qa")
                    await grants.GrantAsync(new VersionGrant(Guid.NewGuid(), copy.Id, null,
                        role, null, purpose, actor, DateTime.UtcNow), default);
            }
            await unit.CompleteAsync();
        }
    }

    internal static async Task PurgeAsync(IServiceScope scope, Guid file, bool commit)
    {
        using (scope)
        {
            var services = scope.ServiceProvider;
            using var unit = services.GetRequiredService<IUnitOfWorkManager>().Begin(isTransactional: true);
            await services.GetRequiredService<IRecycleRepository>().PurgeAsync(file, null, default);
            if (commit) await unit.CompleteAsync();
            else await unit.RollbackAsync();
        }
    }

    internal static async Task RecycleAsync(IServiceScope scope, Guid file, bool restore)
    {
        using (scope)
        {
            var services = scope.ServiceProvider;
            using var unit = services.GetRequiredService<IUnitOfWorkManager>().Begin(isTransactional: true);
            var bin = services.GetRequiredService<IRecycleRepository>();
            if (restore) await bin.RestoreAsync(file, default);
            else await bin.DeleteAsync(file, null, DateTime.UtcNow, default);
            await unit.CompleteAsync();
        }
    }

    internal static async Task SubscribeIndexAsync(string database, string tenant, Guid scope)
    {
        // Install the File subscription before either upload. Observe membership only through its public reader.
        await using var db = new Npgsql.NpgsqlConnection(database);
        await db.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(
            "INSERT INTO source_subscription(scope,tenant,client,enabled) VALUES ($1,$2,'version-index',true)", db);
        command.Parameters.AddWithValue(scope);
        command.Parameters.AddWithValue(tenant);
        await command.ExecuteNonQueryAsync();
    }
}
