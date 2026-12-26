namespace Nexus.File.Tasks;

// Local request boundary. Never expose the subject proof through an application service.
public interface IFileBatchRequest
{
    Task<string> RequireAsync(Guid actor, string operation, Guid? existingTask, CancellationToken ct);
}
