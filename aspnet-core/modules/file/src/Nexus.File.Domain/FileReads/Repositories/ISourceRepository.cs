namespace Nexus.File.FileReads;

public interface ISourceRepository
{
    Task<long?> RevisionAsync(string tenant, Guid scope, string client, CancellationToken ct);

    Task<SourceMember[]> MembersAsync(Guid[] roles, Guid[] names, Guid after, CancellationToken ct);

    Task<Guid?> PendingAsync(Guid scope, string tenant, string client, CancellationToken ct);
    Task<(long Revision, string Kind)?> NoticeAsync(Guid id, Guid scope, string tenant, string client, CancellationToken ct);
    Task ConfirmAsync(Guid id, CancellationToken ct);
}
