using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Services;

namespace Nexus.File.Archives;

// 尚无正式许可与样本读取器，只允许隔离装配。
[DisableConventionalRegistration]
public sealed class ArchiveSimulationManager : DomainService
{
    private readonly IArchiveSimulationReader _reader;

    public ArchiveSimulationManager(IArchiveSimulationReader reader)
    {
        _reader = reader;
    }

    public async Task<ArchiveSimulation?> PreviewAsync(Guid manifestId, CancellationToken ct)
    {
        if (manifestId == Guid.Empty) return null;
        var sample = await _reader.ReadAuthorizedAsync(manifestId, ct);
        return sample?.IsAvailable() == true ? new ArchiveSimulation(manifestId, sample) : null;
    }

    // 只判断当前输入是否仍与预演一致，不能据此批准、写入或授予权限。
    public async Task<bool> IsCurrentAsync(ArchiveSimulation preview, CancellationToken ct)
    {
        var current = await _reader.ReadAuthorizedAsync(preview.ManifestId, ct);
        return current?.IsAvailable() == true && preview.Sample.SameAs(current);
    }
}
