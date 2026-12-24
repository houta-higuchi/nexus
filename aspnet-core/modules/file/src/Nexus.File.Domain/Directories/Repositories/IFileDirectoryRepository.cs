namespace Nexus.File.Directories;

public interface IFileDirectoryRepository
{
    // 在调用方的短事务中变更一个来源，返回是否实际改变。空规则 ID 表示手动来源。
    Task<bool> SetSourceAsync(Guid fileId, Guid directoryId, Guid? ruleId, bool present, CancellationToken ct);
}
