using Nexus.File.Tags;
using Nexus.File.Errors;
using Volo.Abp;
using System.Text.Json;
using Nexus.Application.Contracts.Pagination;
using Nexus.File.Directories;
using Volo.Abp.Application.Services;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using Volo.Abp.Users;

namespace Nexus.File.Files;

public class FileAppService : ApplicationService, IFileAppService
{
    private readonly FileTagManager _tagManager;
    private readonly IUnitOfWorkManager _units;
    private readonly IRepository<Tag, Guid> _tags;
    private readonly IRepository<TagValue, Guid> _values;
    private readonly IRepository<FileTag, Guid> _fileTags;
    private readonly ICurrentUser _user;
    private readonly VersionManager _manager;
    private readonly DirectoryManager _tree;
    private readonly IFileDirectoryRepository _locations;
    private readonly IRepository<StoredFile, Guid> _files;
    private readonly IRepository<FileVersion, Guid> _versions;
    private readonly IRepository<Blob, Guid> _blobs;
    private readonly IRepository<FileDirectory, Guid> _links;
    private readonly IRepository<FileDirectorySource, Guid> _sources;
    private readonly IRepository<VirtualDirectory, Guid> _directories;

    public FileAppService(ICurrentUser user, VersionManager manager, DirectoryManager tree,
        IFileDirectoryRepository locations, IRepository<StoredFile, Guid> files, IRepository<FileVersion, Guid> versions,
        IRepository<Blob, Guid> blobs, IRepository<FileDirectory, Guid> links,
        IRepository<FileDirectorySource, Guid> sources, IRepository<VirtualDirectory, Guid> directories,
        IRepository<Tag, Guid> tags, IRepository<TagValue, Guid> values, IRepository<FileTag, Guid> fileTags,
        FileTagManager tagManager, IUnitOfWorkManager units)
    {
        _tagManager = tagManager;
        _units = units;
        _tags = tags;
        _values = values;
        _fileTags = fileTags;
        _user = user;
        _manager = manager;
        _tree = tree;
        _locations = locations;
        _files = files;
        _versions = versions;
        _blobs = blobs;
        _links = links;
        _sources = sources;
        _directories = directories;
    }

    public virtual async Task<PageResultDto<FileItemDto>> GetListAsync(FileListInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var offset = input.GetOffset();
        var files = await _files.GetQueryableAsync();
        var links = await _links.GetQueryableAsync();
        if (input.DirectoryId is Guid id)
        {
            await _tree.RequireAsync(id, ct);
            files = files.Where(f => links.Any(d => d.FileId == f.Id && d.DirectoryId == id));
        }
        if (input.Unfiled) files = files.Where(f => !links.Any(d => d.FileId == f.Id));
        var total = await AsyncExecuter.LongCountAsync(files, ct);
        var query = from f in files
                    join v in await _versions.GetQueryableAsync() on f.CurrentVersionId equals v.Id
                    join b in await _blobs.GetQueryableAsync() on v.BlobId equals b.Id
                    orderby f.Name, f.Id
                    select new FileItemDto(f.Id, f.Name, v.Id, v.VersionNumber, b.FileSize,
                        v.Extension, f.LastModificationTime ?? f.CreationTime);
        return new PageResultDto<FileItemDto>(total,
            await AsyncExecuter.ToListAsync(query.Skip(offset).Take(input.PageSize), ct));
    }

    public virtual async Task<PageResultDto<SourceDto>> GetSourcesAsync(Guid fileId, PageInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var offset = input.GetOffset();
        await _manager.RequireFileAsync(fileId, ct);
        var query = from link in await _links.GetQueryableAsync()
                    join d in await _directories.GetQueryableAsync() on link.DirectoryId equals d.Id
                    join s in await _sources.GetQueryableAsync() on link.Id equals s.FileDirectoryId
                    where link.FileId == fileId
                    orderby d.Id, s.Id
                    select new SourceDto(d.Id, d.Name, s.SourceType, s.RuleId);
        return new PageResultDto<SourceDto>(await AsyncExecuter.LongCountAsync(query, ct),
            await AsyncExecuter.ToListAsync(query.Skip(offset).Take(input.PageSize), ct));
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task AddAsync(Guid fileId, Guid directoryId, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        await _locations.SetSourceAsync(fileId, directoryId, null, true, ct);
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task RemoveAsync(Guid fileId, Guid directoryId, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        await _locations.SetSourceAsync(fileId, directoryId, null, false, ct);
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task MoveAsync(Guid fileId, Guid directoryId, FileDestinationInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        await _tree.MoveAsync(fileId, directoryId, input.DirectoryId, ct);
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task<FileDetailDto> CopyAsync(Guid fileId, CopyFileInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var copy = await _manager.CopyAsync(fileId, ct);
        await _tagManager.AssignAsync(copy, TagSelection.Map(input.Tags), ct);
        if (copy.TagRevision > 0) await _tagManager.ScheduleAsync(copy.Id, ct);
        await _locations.SetSourceAsync(copy.Id, input.DirectoryId, null, true, ct);
        return await DescribeAsync(copy, ct);
    }

    public virtual async Task<FileDetailDto> GetAsync(Guid fileId, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        return await DescribeAsync(await _manager.RequireFileAsync(fileId, ct), ct);
    }

    private async Task<FileDetailDto> DescribeAsync(StoredFile file, CancellationToken ct)
    {
        var version = await _manager.RequireVersionAsync(file, file.CurrentVersionId, ct);
        var blob = await _blobs.GetAsync(version.BlobId, cancellationToken: ct);
        var query = from link in await _fileTags.GetQueryableAsync()
                    join tag in await _tags.GetQueryableAsync() on link.TagId equals tag.Id
                    join value in await _values.GetQueryableAsync() on link.TagValueId equals value.Id into children
                    from child in children.DefaultIfEmpty()
                    where link.FileId == file.Id
                    orderby tag.NormalizedName, child.Value
                    select new FileTagDto(tag.Id, tag.Name, tag.Type, link.TagValueId,
                        child == null ? null : child.Value, tag.IsEnabled && (child == null || child.IsEnabled));
        return new FileDetailDto(file.Id, file.Name, version.Id, version.VersionNumber, blob.FileSize,
            version.Extension, file.LastModificationTime ?? file.CreationTime, file.Description,
            JsonSerializer.Deserialize<JsonElement>(file.Properties), file.CreatorId, file.CreationTime, file.TagRevision,
            (await AsyncExecuter.ToListAsync(query, ct)).ToArray());
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task<FileDetailDto> ReplaceTagsAsync(Guid fileId, ReplaceFileTagsInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        if (input.Tags == null || input.TagRevision is null or < 0) throw new BusinessException(TagErrorCodes.Invalid);
        var file = await _tagManager.ReplaceAsync(fileId, input.TagRevision.Value, TagSelection.Map(input.Tags), ct);
        await _units.Current!.SaveChangesAsync(ct);
        return await DescribeAsync(file, ct);
    }
}
