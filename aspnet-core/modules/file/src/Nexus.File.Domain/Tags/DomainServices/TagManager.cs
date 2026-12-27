using Nexus.File.Recognition;
using Nexus.File.Archives;
using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Guids;

namespace Nexus.File.Tags;

public class TagManager : DomainService
{
    private readonly IRepository<TagRecognitionProfile, Guid> _profiles;
    private readonly ArchiveRuleManager _rules;
    private readonly IRepository<ArchiveRuleItem> _items;
    private readonly IGuidGenerator _ids;
    private readonly ITagRepository _locks;
    private readonly IRepository<Tag, Guid> _tags;
    private readonly IRepository<TagValue, Guid> _values;
    private readonly IRepository<FileTag, Guid> _links;

    public TagManager(IGuidGenerator ids, ITagRepository locks, IRepository<Tag, Guid> tags,
        IRepository<TagValue, Guid> values, IRepository<FileTag, Guid> links, ArchiveRuleManager rules,
        IRepository<ArchiveRuleItem> items, IRepository<TagRecognitionProfile, Guid> profiles)
    {
        _ids = ids;
        _rules = rules;
        _items = items;
        _profiles = profiles;
        _locks = locks;
        _tags = tags;
        _values = values;
        _links = links;
    }

    public virtual async Task<Tag> CreateAsync(string name, string type, CancellationToken ct)
    {
        var tag = new Tag(_ids.Create(), name, type);
        await _locks.RequireAvailableAsync(tag, ct);
        return await _tags.InsertAsync(tag, cancellationToken: ct);
    }

    public virtual async Task<Tag> UpdateAsync(Guid id, string? name, bool? enabled, CancellationToken ct)
    {
        var tag = await _locks.LockAsync(id, ct);
        var oldName = tag.Name;
        tag.Update(name, enabled);
        if (name != null) await _locks.RequireAvailableAsync(tag, ct);
        if (tag.Type == "Normal" && oldName != tag.Name) await _rules.RenameTagAsync(id, ct);
        return tag;
    }

    public virtual async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var tag = await _locks.LockAsync(id, ct);
        tag.RequireIdle();
        if (await _profiles.AnyAsync(p => p.Id == id, ct) || await _items.AnyAsync(i => i.TagId == id, ct) ||
            await _values.AnyAsync(v => v.TagId == id, ct) || await _links.AnyAsync(f => f.TagId == id, ct))
            throw new BusinessException(TagErrorCodes.InUse);
        await _tags.DeleteAsync(tag, cancellationToken: ct);
    }

    public virtual Task<TagValue> CreateValueAsync(Guid id, string value, CancellationToken ct) =>
        CreateValueAsync(id, value, null, ct);

    public virtual async Task<TagValue> CreateValueAsync(Guid id, string value, Guid? scopeId, CancellationToken ct)
    {
        var tag = await _locks.LockAsync(id, ct);
        var candidate = new TagValue(_ids.Create(), tag, value, scopeId);
        var current = await _values.FindAsync(v => v.TagId == id && v.ScopeId == scopeId && v.Value == value,
            cancellationToken: ct);
        tag.RequireEnabled(current);
        return current ?? await _values.InsertAsync(candidate, cancellationToken: ct);
    }

    private async Task<TagValue> LockValueAsync(Guid id, Guid valueId, Guid? scopeId, CancellationToken ct)
    {
        await _locks.LockAsync(id, ct);
        return await _values.FindAsync(v => v.TagId == id && v.ScopeId == scopeId && v.Id == valueId, cancellationToken: ct)
            ?? throw new BusinessException(TagErrorCodes.Missing);
    }

    public virtual Task<TagValue> UpdateValueAsync(Guid id, Guid valueId, bool? enabled, CancellationToken ct) =>
        UpdateValueAsync(id, valueId, enabled, null, ct);

    public virtual async Task<TagValue> UpdateValueAsync(
        Guid id, Guid valueId, bool? enabled, Guid? scopeId, CancellationToken ct)
    {
        var value = await LockValueAsync(id, valueId, scopeId, ct);
        value.SetEnabled(enabled ?? throw new BusinessException(TagErrorCodes.Invalid));
        return value;
    }

    public virtual async Task DeleteValueAsync(Guid id, Guid valueId, CancellationToken ct)
    {
        var value = await LockValueAsync(id, valueId, null, ct);
        if (await _links.AnyAsync(f => f.TagId == id && f.TagValueId == valueId, ct))
            throw new BusinessException(TagErrorCodes.InUse);
        await _values.DeleteAsync(value, cancellationToken: ct);
    }
}
