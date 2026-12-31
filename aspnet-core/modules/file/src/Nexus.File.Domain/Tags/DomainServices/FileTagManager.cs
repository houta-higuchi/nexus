using Nexus.File.Recognition;
using Nexus.File.Errors;
using Nexus.File.Files;
using Nexus.File.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Guids;

namespace Nexus.File.Tags;

public class FileTagManager : DomainService
{
    private readonly IRepository<FileTask, Guid> _tasks;
    private readonly IGuidGenerator _ids;
    private readonly ILegacyTagSourceRepository _legacy;
    private readonly ITagRepository _tags;
    private readonly IRepository<FileTag, Guid> _links;

    public FileTagManager(IGuidGenerator ids, ITagRepository tags, IRepository<FileTag, Guid> links,
        IRepository<FileTask, Guid> tasks, ILegacyTagSourceRepository legacy)
    {
        _legacy = legacy;
        _tasks = tasks;
        _ids = ids;
        _tags = tags;
        _links = links;
    }

    public virtual async Task ValidateAsync((string Name, string? Value)[] input, CancellationToken ct)
    {
        await ResolveAsync(input, false, ct);
    }

    public virtual async Task AssignAsync(StoredFile file, (string Name, string? Value)[] input, CancellationToken ct)
    {
        if (input.Length == 0) return;
        var resolved = await ResolveAsync(input, true, ct);
        var links = resolved.Select(r => new FileTag(_ids.Create(), file.Id, r.Tag, r.Value));
        await _links.InsertManyAsync(links.ToArray(), cancellationToken: ct);
        file.ChangeTags();
    }

    public virtual async Task<StoredFile> ReplaceAsync(Guid fileId, long revision,
        (string Name, string? Value)[] input, CancellationToken ct)
    {
        var file = await _tags.LockFileAsync(fileId, ct);
        if (file.TagRevision != revision) throw new BusinessException(TagErrorCodes.RevisionConflict);
        var current = (await _links.GetListAsync(l => l.FileId == fileId, cancellationToken: ct))
            .ToDictionary(l => (l.TagId, l.TagValueId));
        var resolved = await ResolveAsync(input, true, ct, current.Keys.ToHashSet());
        var added = new List<FileTag>();
        foreach (var (tag, value) in resolved)
        {
            if (!current.Remove((tag.Id, value?.Id)))
                added.Add(new FileTag(_ids.Create(), fileId, tag, value));
        }
        if (added.Count == 0 && current.Count == 0) return file;
        if (current.Count > 0) await _links.DeleteManyAsync(current.Values, cancellationToken: ct);
        if (added.Count > 0) await _links.InsertManyAsync(added, cancellationToken: ct);
        file.ChangeTags();
        await ScheduleAsync(file.Id, ct);
        return file;
    }

    public virtual async Task ChangeAsync(Guid fileId, (string Name, string? Value)[] input, bool add,
        CancellationToken ct, bool allowProtectedRemoval = false)
    {
        var file = await _tags.LockFileAsync(fileId, ct);
        var current = (await _links.GetListAsync(l => l.FileId == fileId, cancellationToken: ct))
            .ToDictionary(l => (l.TagId, l.TagValueId));
        var selected = await ResolveAsync(input, add, ct, current.Keys.ToHashSet());
        var changes = new List<FileTag>();
        foreach (var (tag, value) in selected)
        {
            if (current.TryGetValue((tag.Id, value?.Id), out var link))
            {
                if (!add) changes.Add(link);
            }
            else if (add) changes.Add(new FileTag(_ids.Create(), file.Id, tag, value));
        }
        if (changes.Count == 0) return;
        if (!add && !allowProtectedRemoval && await _legacy.HasActiveLinksAsync(changes.Select(t => t.Id).ToArray(), ct))
            throw new BusinessException(FileTaskErrorCodes.Denied);
        if (add) await _links.InsertManyAsync(changes, cancellationToken: ct);
        else await _links.DeleteManyAsync(changes, cancellationToken: ct);
        file.ChangeTags();
        await ScheduleAsync(file.Id, ct);
    }

    public virtual async Task ScheduleAsync(Guid fileId, CancellationToken ct)
    {
        await _tasks.InsertAsync(new FileTask(_ids.Create(), fileId), cancellationToken: ct);
    }

    private async Task<List<(Tag Tag, TagValue? Value)>> ResolveAsync(
        (string Name, string? Value)[] input, bool create, CancellationToken ct,
        HashSet<(Guid TagId, Guid? ValueId)>? current = null)
    {
        var result = new List<(Tag, TagValue?)>();
        if (input.Length == 0) return result;
        var keys = input.Select(i => (Name: Tag.Normalize(i.Name), i.Value)).Distinct().ToArray();
        var names = keys.Select(k => k.Name).Distinct().ToArray();
        var tags = (await _tags.LockNamesAsync(names, ct)).ToDictionary(t => t.NormalizedName);
        if (tags.Count != names.Length) throw new BusinessException(TagErrorCodes.Missing);

        var candidates = new List<TagValue>();
        foreach (var key in keys)
        {
            var tag = tags[key.Name];
            tag.ValidateValue(key.Value);
            if (key.Value != null) candidates.Add(new TagValue(_ids.Create(), tag, key.Value));
        }
        var values = (await _tags.ResolveValuesAsync(candidates.ToArray(), create, ct))
            .ToDictionary(v => v.Identity());
        foreach (var key in keys)
        {
            var tag = tags[key.Name];
            var value = key.Value == null ? null : values.GetValueOrDefault((tag.Id, null, key.Value));
            if ((create || current == null) && current?.Contains((tag.Id, value?.Id)) != true)
                tag.RequireEnabled(value);
            result.Add((tag, value));
        }
        return result;
    }
}
