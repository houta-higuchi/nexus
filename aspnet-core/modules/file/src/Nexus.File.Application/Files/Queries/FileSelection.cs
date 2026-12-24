using Nexus.File.Directories;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;

namespace Nexus.File.Files;

public sealed class FileSelection : ITransientDependency
{
    private readonly IRepository<StoredFile, Guid> _files;
    private readonly IRepository<FileDirectory, Guid> _links;
    private readonly DirectoryManager _tree;

    public FileSelection(IRepository<StoredFile, Guid> files, IRepository<FileDirectory, Guid> links, DirectoryManager tree)
    {
        _files = files;
        _links = links;
        _tree = tree;
    }

    public async Task<IQueryable<StoredFile>> MatchAsync(FileListInput input, CancellationToken ct)
    {
        var files = await _files.GetQueryableAsync();
        var links = await _links.GetQueryableAsync();
        if (input.DirectoryId is Guid id)
        {
            await _tree.RequireAsync(id, ct);
            files = files.Where(f => links.Any(d => d.FileId == f.Id && d.DirectoryId == id));
        }
        if (input.Unfiled) files = files.Where(f => !links.Any(d => d.FileId == f.Id));
        return files;
    }
}
