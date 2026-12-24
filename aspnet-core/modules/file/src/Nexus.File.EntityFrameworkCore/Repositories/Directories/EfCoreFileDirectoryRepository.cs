using Microsoft.EntityFrameworkCore;
using Nexus.File.Directories;
using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Guids;

namespace Nexus.File.EntityFrameworkCore.Directories;

public sealed class EfCoreFileDirectoryRepository : IFileDirectoryRepository, ITransientDependency
{
    private readonly IDbContextProvider<FileDbContext> _databases;
    private readonly IDirectoryRepository _tree;
    private readonly IGuidGenerator _ids;

    public EfCoreFileDirectoryRepository(IDbContextProvider<FileDbContext> databases, IGuidGenerator ids,
        IDirectoryRepository tree)
    {
        _databases = databases;
        _tree = tree;
        _ids = ids;
    }

    public async Task<bool> SetSourceAsync(Guid fileId, Guid directoryId, Guid? ruleId, bool present, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        if (db.Database.CurrentTransaction == null) throw new InvalidOperationException("目录关联需要事务。");

        // 关联可能尚未创建或正被解除，用稳定存在的文件行串行同文件的变更。
        if (!await db.Files.FromSqlInterpolated($"""SELECT * FROM "Files" WHERE "Id" = {fileId} FOR UPDATE""")
            .AnyAsync(ct)) throw new BusinessException(UploadErrorCodes.FileMissing);
        await _tree.RequireWritableAsync(directoryId, ct);

        var link = await db.FileDirectories.SingleOrDefaultAsync(
            d => d.FileId == fileId && d.DirectoryId == directoryId, ct);
        if (link == null)
        {
            if (!present) return false;
            link = new FileDirectory(_ids.Create(), fileId, directoryId);
            db.FileDirectories.Add(link);
        }

        var sources = db.FileDirectorySources.Where(s => s.FileDirectoryId == link.Id);
        var source = await sources.SingleOrDefaultAsync(s => s.RuleId == ruleId, ct);
        if (present == (source != null)) return false;
        if (present)
        {
            db.FileDirectorySources.Add(new FileDirectorySource(_ids.Create(), link.Id, ruleId, fileId));
        }
        else
        {
            db.FileDirectorySources.Remove(source!);
            if (!await sources.AnyAsync(s => s.Id != source!.Id, ct))
                db.FileDirectories.Remove(link);
        }
        await db.SaveChangesAsync(ct);
        return true;
    }
}
