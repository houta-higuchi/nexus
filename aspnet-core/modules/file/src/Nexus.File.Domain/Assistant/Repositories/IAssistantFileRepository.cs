namespace Nexus.File.Assistant;

public interface IAssistantFileRepository
{
    Task<AssistantReceipt?> FindAsync(AssistantReceiptKey key, Guid id, CancellationToken ct);
    Task AddAsync(AssistantReceiptKey key, AssistantReceipt receipt, byte[]? content, CancellationToken ct);

    Task<byte[]> ContentAsync(Guid tenant, Guid actor, Guid file, Guid version, long now, CancellationToken ct);

    Task<long> SnapshotTimeAsync(CancellationToken ct);
    Task<bool> HasDirectoriesAsync(Guid[] directories, CancellationToken ct);
    Task<FrozenCsv[]> FreezeAsync(Guid[] directories, (Guid File, Guid Version)[] grants, CancellationToken ct);
    Task<bool> RetainedAsync(Guid id, (Guid File, Guid Version)[] grants, Guid? file, Guid? version, CancellationToken ct);
    Task<FrozenCsv[]> PageAsync(Guid id, int offset, int size, CancellationToken ct);
    Task<bool> AdvanceAsync(Guid tenant, Guid actor, Guid id, int offset, int next, long now, CancellationToken ct);

    Task<Guid[]> ExpireAsync(Guid tenant, string kind, long now, CancellationToken ct);
}
