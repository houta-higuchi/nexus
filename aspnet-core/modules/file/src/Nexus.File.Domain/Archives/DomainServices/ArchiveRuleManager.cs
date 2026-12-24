using Nexus.File.Directories;
using Nexus.File.Errors;
using Nexus.File.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Guids;

namespace Nexus.File.Archives;

public class ArchiveRuleManager : DomainService
{
    private readonly IArchiveRuleRepository _locks;
    private readonly IDirectoryRepository _tree;
    private readonly IRepository<ArchiveRule, Guid> _rules;
    private readonly IRepository<ArchiveRuleItem> _items;
    private readonly IRepository<FileTask, Guid> _tasks;
    private readonly IGuidGenerator _ids;

    public ArchiveRuleManager(IArchiveRuleRepository locks, IDirectoryRepository tree, IRepository<ArchiveRule, Guid> rules,
        IRepository<ArchiveRuleItem> items, IRepository<FileTask, Guid> tasks, IGuidGenerator ids)
    {
        _locks = locks;
        _tree = tree;
        _rules = rules;
        _items = items;
        _tasks = tasks;
        _ids = ids;
    }

    public virtual async Task<ArchiveRule> SaveAsync(Guid? id, string name, Guid root, Guid[] tags,
        bool? enabled, long? revision, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Contains('\0') || tags is not { Length: > 0 } ||
            tags.Distinct().Count() != tags.Length || !enabled.HasValue || id.HasValue != revision.HasValue)
            throw new BusinessException(ArchiveErrorCodes.Invalid);
        await _tree.LockTreeAsync(ct);
        await _tree.RequireWritableAsync(root, ct);
        await _locks.LockTagsAsync(tags, ct);
        ArchiveRule rule;
        if (id.HasValue)
        {
            rule = await _locks.LockAsync(id.Value, ct);
            rule.Configure(name, root, enabled.Value, revision!.Value);
            await _locks.ClearItemsAsync(rule.Id, ct);
        }
        else
        {
            rule = new ArchiveRule(_ids.Create(), name, root, enabled.Value);
            await _rules.InsertAsync(rule, cancellationToken: ct);
        }
        await _items.InsertManyAsync(tags.Select((tag, index) => new ArchiveRuleItem(rule.Id, index, tag)), cancellationToken: ct);
        if (rule.IsEnabled) await ScheduleAsync(rule, ct);
        return rule;
    }

    public virtual async Task RenameTagAsync(Guid tagId, CancellationToken ct)
    {
        foreach (var rule in await _locks.LockReferencesAsync(tagId, ct))
        {
            rule.Revise();
            if (rule.IsEnabled) await ScheduleAsync(rule, ct);
        }
    }

    public virtual async Task DeleteAsync(Guid id, long revision, CancellationToken ct)
    {
        var rule = await _locks.LockAsync(id, ct);
        rule.Delete(revision);
        await ScheduleAsync(rule, ct);
    }

    private Task ScheduleAsync(ArchiveRule rule, CancellationToken ct) =>
        _tasks.InsertAsync(FileTask.Recalculate(_ids.Create(), rule.Id, rule.Revision), cancellationToken: ct);
}
