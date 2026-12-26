using Microsoft.Extensions.Configuration;
using Nexus.File.Errors;
using Nexus.File.Files;
using Volo.Abp;
using Nexus.File.Tasks;
using Nexus.File.Uploads;
using Volo.Abp.Authorization;
using Volo.Abp.DynamicProxy;
using Volo.Abp.Users;

namespace Nexus.File.Permissions;

internal sealed class FileEntryInterceptor : AbpInterceptor
{
    private readonly IConfiguration _settings;
    private readonly IFileEntry _entry;
    private readonly ICurrentUser _user;

    public FileEntryInterceptor(IFileEntry entry, ICurrentUser user, IConfiguration settings)
    {
        _settings = settings;
        _entry = entry;
        _user = user;
    }

    public override Task InterceptAsync(IAbpMethodInvocation invocation)
    {
        if (!FileCutover.IsRetired(_settings)) return invocation.ProceedAsync();
        var name = invocation.Method.Name;
        var operation = _entry.GetOperation();
        // Internal preview uses its own single-purpose ticket.
        if (invocation.TargetObject is IPreviewAppService && name == nameof(IPreviewAppService.SourceAsync))
            return invocation.ProceedAsync();
        var expected = invocation.TargetObject switch
        {
            IUploadAppService when name.EndsWith("Async", StringComparison.Ordinal) => "File.Upload." + name[..^5],
            IFileTaskAppService when name == nameof(IFileTaskAppService.BatchAsync) => "File.FileTask.Batch",
            IFileTaskAppService when name == nameof(IFileTaskAppService.GetAsync) => "File.FileTask.Get",
            IFileAppService when name == nameof(IFileAppService.GetListAsync) => "File.File.List",
            IFileAppService when name == nameof(IFileAppService.GetAsync) => "File.File.Get",
            IVersionAppService when name == nameof(IVersionAppService.GetAsync) =>
                invocation.Arguments[1] == null ? "File.Version.Download" : "File.Version.DownloadVersion",
            IVersionAppService when name == nameof(IVersionAppService.OpenReadAsync) &&
                operation is "File.Version.Download" or "File.Version.DownloadVersion" => operation,
            _ => null
        };
        if (expected == null || expected != operation || _entry.GetActor() != _user.Id)
            throw new AbpAuthorizationException();
        if (invocation.TargetObject is IFileAppService or IVersionAppService)
        {
            var ids = _entry.GetFileIds();
            if (ids == null || invocation.Arguments[0] is Guid fileId && !ids.Contains(fileId))
                throw new BusinessException(FileAccessErrorCodes.ScopeDenied);
            if (invocation.Arguments[0] is FileListInput input &&
                (input.DirectoryId != null || input.IncludeDescendants || input.Tag != null ||
                    input.TagMode != null || input.Archive != null || input.Unfiled))
                throw new BusinessException(FileAccessErrorCodes.ScopeDenied);
        }
        return invocation.ProceedAsync();
    }
}
