namespace Nexus.File.Assistant;

public interface IAssistantFileRepository
{
    Task<AssistantReceipt?> FindAsync(Guid tenant, Guid actor, string kind, Guid requestId, Guid id, CancellationToken ct);
    Task AddAsync(Guid tenant, Guid actor, string kind, Guid requestId, string fingerprint, string client,
        Guid id, Guid? version, long expires, string payload, byte[]? content, CancellationToken ct);

    Task<byte[]> ContentAsync(Guid tenant, Guid actor, Guid file, Guid version, long now, CancellationToken ct);

    Task<bool> HasDirectoriesAsync(Guid[] directories, CancellationToken ct);
    Task<FrozenCsv[]> FreezeAsync(Guid[] directories, (Guid File, Guid Version)[] grants, CancellationToken ct);
    Task<bool> RetainedAsync(FrozenCsv[] items, CancellationToken ct);
    Task<bool> AdvanceAsync(Guid tenant, Guid actor, Guid id, int offset, int next, long now, CancellationToken ct);

    Task<Guid[]> ExpireAsync(Guid tenant, string kind, long now, CancellationToken ct);
}
