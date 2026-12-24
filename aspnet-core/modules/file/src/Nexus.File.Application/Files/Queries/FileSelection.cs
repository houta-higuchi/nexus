using Nexus.File.Directories;
using Nexus.File.Tags;
using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;

namespace Nexus.File.Files;

public sealed class FileSelection : ITransientDependency
{
    private readonly IRepository<StoredFile, Guid> _files;
    private readonly IRepository<FileDirectory, Guid> _links;
    private readonly IRepository<Tag, Guid> _tags;
    private readonly IRepository<TagValue, Guid> _values;
    private readonly IRepository<FileTag, Guid> _fileTags;
    private readonly IRepository<FileVersion, Guid> _versions;
    private readonly IRepository<Blob, Guid> _blobs;
    private readonly IDirectoryRepository _directories;
    private readonly IFileSearchRepository _search;
    private readonly DirectoryManager _tree;

    public FileSelection(IRepository<StoredFile, Guid> files, IRepository<FileDirectory, Guid> links, DirectoryManager tree,
        IRepository<Tag, Guid> tags, IRepository<TagValue, Guid> values, IRepository<FileTag, Guid> fileTags,
        IRepository<FileVersion, Guid> versions, IRepository<Blob, Guid> blobs, IDirectoryRepository directories,
        IFileSearchRepository search)
    {
        _files = files;
        _links = links;
        _tree = tree;
        _versions = versions;
        _blobs = blobs;
        _directories = directories;
        _search = search;
        _tags = tags;
        _values = values;
        _fileTags = fileTags;
    }

    public static void Validate(FileListInput input)
    {
        if (input.MinSize < 0 || input.MaxSize < 0 || input.MinSize > input.MaxSize ||
            input.CreatedFrom >= input.CreatedTo || input.ModifiedFrom >= input.ModifiedTo ||
            input.Archive is not (null or "filed" or "unfiled") || input.TagMode is not (null or "AND" or "OR") ||
            input.Extensions?.Any(string.IsNullOrWhiteSpace) == true || input.Tag?.Any(string.IsNullOrWhiteSpace) == true)
            throw new BusinessException(FileSearchErrorCodes.Invalid);
    }

    public static bool IsEmpty(FileListInput input) =>
        input.DirectoryId == null && !input.IncludeDescendants && !input.Unfiled && input.Archive == null &&
        input.Q == null && input.Tag == null && input.TagMode == null && input.FileName == null && !input.ExactName &&
        input.Source == null && input.CreatorId == null && input.CreatedFrom == null && input.CreatedTo == null &&
        input.ModifiedFrom == null && input.ModifiedTo == null && input.ContentType == null &&
        input.Extensions == null && input.MinSize == null && input.MaxSize == null;

    public async Task<(IQueryable<StoredFile> Files, IQueryable<Guid> Exact)> MatchAsync(FileListInput input, CancellationToken ct)
    {
        Validate(input);
        var files = await _files.GetQueryableAsync();
        var exact = files.Where(f => false).Select(f => f.Id);
        var links = await _links.GetQueryableAsync();
        if (input.DirectoryId is Guid id)
        {
            await _tree.RequireAsync(id, ct);
            if (input.IncludeDescendants)
            {
                var tree = await _directories.SubtreeAsync(id);
                files = files.Where(f => links.Any(d => d.FileId == f.Id && tree.Contains(d.DirectoryId)));
            }
            else files = files.Where(f => links.Any(d => d.FileId == f.Id && d.DirectoryId == id));
        }
        if (input.Unfiled || input.Archive == "unfiled") files = files.Where(f => !links.Any(d => d.FileId == f.Id));
        if (input.Archive == "filed") files = files.Where(f => links.Any(d => d.FileId == f.Id));
        files = await FilterMetadataAsync(files, input);

        IQueryable<Guid>? any = null;
        foreach (var condition in input.Tag ?? [])
        {
            var tokens = condition.Split(':', 2);
            var match = await TaggedAsync(tokens[0], tokens.ElementAtOrDefault(1));
            if (input.TagMode == "OR") any = any == null ? match : any.Concat(match);
            else files = files.Where(f => match.Contains(f.Id));
        }
        if (any != null) files = files.Where(f => any.Contains(f.Id));
        if (input.Q is { Length: > 0 } term)
        {
            var parts = term.Split(':', 2);
            if (parts.Length == 2)
            {
                var tagged = await TaggedAsync(parts[0], parts[1]);
                files = files.Where(f => tagged.Contains(f.Id));
            }
            else
            {
                var normalized = term.ToUpperInvariant();
                var tags = from link in await _fileTags.GetQueryableAsync()
                           join tag in await _tags.GetQueryableAsync() on link.TagId equals tag.Id
                           join value in await _values.GetQueryableAsync() on link.TagValueId equals value.Id into children
                           from child in children.DefaultIfEmpty()
                           select new { link.FileId, tag.NormalizedName, link.TagValueId, Value = child.Value };
                exact = tags.Where(t => t.TagValueId == null ? t.NormalizedName == normalized : t.Value == term)
                    .Select(t => t.FileId);
                var partial = tags.Where(t => t.TagValueId == null
                    ? t.NormalizedName.Contains(normalized) : t.Value.Contains(term)).Select(t => t.FileId);
                files = files.Where(f => f.Name.Contains(term) || partial.Contains(f.Id));
            }
        }
        return (files, exact);
    }

    private async Task<IQueryable<StoredFile>> FilterMetadataAsync(IQueryable<StoredFile> files, FileListInput input)
    {
        if (input.FileName is { Length: > 0 } name)
            files = input.ExactName ? files.Where(f => f.Name == name) : files.Where(f => f.Name.Contains(name));
        if (input.CreatorId is Guid creator) files = files.Where(f => f.CreatorId == creator);
        if (input.CreatedFrom is { } start) files = files.Where(f => f.CreationTime >= start.UtcDateTime);
        if (input.CreatedTo is { } end) files = files.Where(f => f.CreationTime < end.UtcDateTime);
        if (input.ModifiedFrom is { } fromDate)
            files = files.Where(f => (f.LastModificationTime ?? f.CreationTime) >= fromDate.UtcDateTime);
        if (input.ModifiedTo is { } toDate)
            files = files.Where(f => (f.LastModificationTime ?? f.CreationTime) < toDate.UtcDateTime);
        if (input.Source is { Length: > 0 } source)
        {
            var ids = await _search.FromSourceAsync(source);
            files = files.Where(f => ids.Contains(f.Id));
        }
        if (input.ContentType == null && input.Extensions is not { Length: > 0 } &&
            input.MinSize == null && input.MaxSize == null) return files;

        var versions = await _versions.GetQueryableAsync();
        if (input.ContentType is { } type)
        {
            var mime = type.ToLowerInvariant();
            versions = versions.Where(v => v.ContentType.ToLower() == mime || v.ContentType.ToLower().StartsWith(mime + ";"));
        }
        if (input.Extensions is { Length: > 0 })
        {
            var suffixes = input.Extensions.Select(x => "." + x.TrimStart('.').ToLowerInvariant()).ToArray();
            versions = versions.Where(v => suffixes.Contains(v.Extension.ToLower()));
        }
        if (input.MinSize.HasValue || input.MaxSize.HasValue)
        {
            var blobs = await _blobs.GetQueryableAsync();
            if (input.MinSize is long min) blobs = blobs.Where(b => b.FileSize >= min);
            if (input.MaxSize is long max) blobs = blobs.Where(b => b.FileSize <= max);
            versions = versions.Where(v => blobs.Any(b => b.Id == v.BlobId));
        }
        return files.Where(f => versions.Any(v => v.Id == f.CurrentVersionId));
    }

    private async Task<IQueryable<Guid>> TaggedAsync(string name, string? value)
    {
        var key = Tag.Normalize(name);
        var links = from link in await _fileTags.GetQueryableAsync()
                    join tag in await _tags.GetQueryableAsync() on link.TagId equals tag.Id
                    where tag.NormalizedName == key
                    select link;
        if (value == null) return links.Where(link => link.TagValueId == null).Select(link => link.FileId);
        return from link in links
               join child in await _values.GetQueryableAsync() on link.TagValueId equals child.Id
               where child.Value == value
               select link.FileId;
    }
}
