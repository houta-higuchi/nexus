using Nexus.File.Recognition;
using Nexus.File.Tasks;
using Volo.Abp.Guids;
using Nexus.File.Archives;
using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace Nexus.File.Tags;

public class TagMergeManager : DomainService
{
    private readonly IGuidGenerator _ids;
    private readonly ILegacyTagSourceRepository _legacy;
    private readonly IRepository<FileTask, Guid> _tasks;
    private readonly ITagRepository _tags;
    private readonly IArchiveRuleRepository _rules;
    private readonly IRepository<ArchiveRuleItem> _items;

    public TagMergeManager(ITagRepository tags, IArchiveRuleRepository rules, IRepository<ArchiveRuleItem> items,
        IGuidGenerator ids, IRepository<FileTask, Guid> tasks, ILegacyTagSourceRepository legacy)
    {
        _legacy = legacy;
        _tasks = tasks;
        _ids = ids;
        _tags = tags;
        _rules = rules;
        _items = items;
    }

    public virtual async Task<Guid> StartAsync(Guid sourceId, Guid targetId, CancellationToken ct)
    {
        if (sourceId == targetId) throw new BusinessException(TagErrorCodes.Invalid);
        var pair = new Dictionary<Guid, Tag>();
        foreach (var id in new[] { sourceId, targetId }.Order())
            pair[id] = await _tags.LockAsync(id, ct);
        if (pair.Values.Any(t => t.Type != "Normal")) throw new BusinessException(TagErrorCodes.Invalid);
        pair[targetId].RequireEnabled(null);
        var rules = await _rules.LockReferencesAsync(sourceId, ct);
        var ids = rules.Select(r => r.Id).ToArray();
        var items = await _items.GetListAsync(i => ids.Contains(i.RuleId) &&
            (i.TagId == sourceId || i.TagId == targetId), cancellationToken: ct);
        var duplicates = items.GroupBy(i => i.RuleId).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        if (duplicates.Count != 0)
            throw new BusinessException(TagErrorCodes.MergeConflict).WithData("conflicts",
                rules.Where(r => duplicates.Contains(r.Id)).Select(r => new { r.Id, r.Name, r.IsEnabled }).ToArray());

        // 合并没有逐文件委派复核。在预约标签、修改规则之前拒绝会撤回历史来源的任务。
        if (await _legacy.HasActiveTagAsync(sourceId, ct)) throw new BusinessException(TagErrorCodes.InUse);
        var taskId = _ids.Create();
        pair[sourceId].Reserve(taskId, true);
        pair[targetId].Reserve(taskId, false);
        var affected = items.Where(i => i.TagId == sourceId).ToDictionary(i => i.RuleId);
        foreach (var rule in rules)
        {
            // 等待锁期间规则可能已移除源项，以锁定后重新读取的配置为准。
            if (!affected.TryGetValue(rule.Id, out var item)) continue;
            item.ReplaceTag(targetId);
            rule.Revise();
            if (rule.IsEnabled)
                await _tasks.InsertAsync(FileTask.Recalculate(_ids.Create(), rule.Id, rule.Revision), cancellationToken: ct);
        }
        await _tasks.InsertAsync(FileTask.MergeTags(taskId, sourceId, targetId), cancellationToken: ct);
        return taskId;
    }

    public virtual async Task<int?> TransferAsync(Guid sourceId, Guid targetId, CancellationToken ct)
    {
        var changed = await _tags.TransferAsync(sourceId, targetId, 500, ct);
        if (changed == null) return null;
        if (changed.Length > 0)
            await _tasks.InsertManyAsync(changed.Select(id => new FileTask(_ids.Create(), id)), cancellationToken: ct);
        return changed.Length;
    }

    public virtual async Task FinishAsync(Guid taskId, Guid sourceId, Guid targetId, CancellationToken ct)
    {
        foreach (var id in new[] { sourceId, targetId }.Order())
            (await _tags.LockAsync(id, ct)).FinishMerge(taskId);
    }
}
