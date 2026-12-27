using Nexus.File.Errors;
using Nexus.File.Tags;
using Volo.Abp;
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
        var targets = new List<SchemeTarget>();
        foreach (var rule in rules.OrderBy(rule => rule.TagId))
        {
            var tag = await _tags.LockAsync(rule.TagId, ct);
            var profile = await _profiles.FindAsync(rule.TagId, cancellationToken: ct);
            if (profile != null && profile.Definition.ScopeId != scopeId) throw new AbpAuthorizationException();
            if (profile == null || !profile.Definition.Enabled || tag.Type != "Category" || !tag.IsEnabled || tag.MergeSource)
                throw new BusinessException(SchemeDraftErrorCodes.TargetUnavailable);
            targets.Add(new SchemeTarget(rule.TagId, profile.Revision, profile.Definition));
        }
        return targets;
    }
}
