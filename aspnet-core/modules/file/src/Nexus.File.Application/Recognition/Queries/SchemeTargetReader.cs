using Nexus.File.Tags;
using Volo.Abp.Authorization;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;

namespace Nexus.File.Recognition;

public sealed class SchemeTargetReader : ITransientDependency
{
    private readonly ITagRepository _tags;
    private readonly IRepository<TagRecognitionProfile, Guid> _profiles;

    public SchemeTargetReader(ITagRepository tags, IRepository<TagRecognitionProfile, Guid> profiles)
    {
        _tags = tags;
        _profiles = profiles;
    }

    public async Task<IReadOnlyList<SchemeTarget>> LockAsync(
        IReadOnlyList<FilenameRule> rules, Guid? scopeId, CancellationToken ct)
    {
        var ids = rules.Select(rule => rule.TagId).Order().ToArray();
        var tags = new List<Tag>(ids.Length);
        foreach (var id in ids)
            tags.Add(await _tags.LockAsync(id, ct));

        // 标签锁也保护定义的写入，全部锁定后再一次性读取定义。
        var profiles = await _profiles.GetListAsync(profile => ids.Contains(profile.Id), cancellationToken: ct);
        if (profiles.Any(profile => profile.Definition.ScopeId != scopeId)) throw new AbpAuthorizationException();
        var byId = profiles.ToDictionary(profile => profile.Id);
        return tags.Select(tag => SchemeTarget.From(tag, byId.GetValueOrDefault(tag.Id))).ToArray();
    }
}
