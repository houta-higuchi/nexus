namespace Nexus.File.Files;

public interface IFileOperationContext
{
    Task SetAsync(Guid? actor, CancellationToken ct, Guid? source = null, bool manualTagEdit = false);
}
