using System.Collections.Concurrent;
using System.Security.Cryptography;
using Volo.Abp.DependencyInjection;

namespace Nexus.File.Files;

// 票据只在发起转换的 API 实例内生效，转换结束或取消后立即撤销。
public sealed class PreviewSources : ISingletonDependency
{
    private readonly ConcurrentDictionary<string, (Guid File, Guid Version, string Name)> _active =
        new ConcurrentDictionary<string, (Guid, Guid, string)>();

    public PreviewSources()
    {
    }

    public string Add(Guid fileId, Guid versionId, string name)
    {
        var ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _active[ticket] = (fileId, versionId, name);
        return ticket;
    }

    public (Guid File, Guid Version)? Find(string? ticket, string name) =>
        ticket != null && _active.TryGetValue(ticket, out var entry) && entry.Name == name
            ? (entry.File, entry.Version) : null;

    public void Remove(string ticket) => _active.TryRemove(ticket, out _);
}
