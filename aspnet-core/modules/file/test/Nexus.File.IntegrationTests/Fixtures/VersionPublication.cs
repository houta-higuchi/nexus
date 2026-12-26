using Microsoft.Extensions.DependencyInjection;
using Nexus.File.Files;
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
}
