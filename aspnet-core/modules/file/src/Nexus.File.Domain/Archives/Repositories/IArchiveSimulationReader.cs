namespace Nexus.File.Archives;

// 每次按当前主体、预演用途和固定清单重新核权。只返回可完整披露的样本，缺少许可时返回 null。
public interface IArchiveSimulationReader
{
    Task<ArchiveSimulationSample?> ReadAuthorizedAsync(Guid manifestId, CancellationToken ct);
}
