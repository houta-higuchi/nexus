using Nexus.File.Tasks;

namespace Nexus.File.Archives;

public interface IArchiveRepository
{
    Task FinishDeletionAsync(Guid ruleId, long revision, CancellationToken ct);

    Task<ArchivePlan[]> ReadAsync(FileTask task, ArchiveProgress? progress, int size, CancellationToken ct);

    // 非事务性工作单元。数据库批量接收计划，逐文件校验并独立提交。
    Task ApplyAsync(FileTask task, ArchivePlan[] plans, CancellationToken ct);
}
