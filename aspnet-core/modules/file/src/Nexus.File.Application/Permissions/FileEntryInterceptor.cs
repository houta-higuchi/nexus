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
        var name = invocation.Method.Name;
        try
        {
            if (!FileCutover.IsRetired(_settings)) return invocation.ProceedAsync();
        }
        catch (BusinessException error) when (error.Code == UploadErrorCodes.DefaultStorageUnavailable &&
            error.InnerException is DirectoryNotFoundException &&
            invocation.TargetObject is IFileTaskAppService && name == nameof(IFileTaskAppService.GetListAsync) &&
            invocation.Arguments[0] is TaskListInput { Type: "Thumbnail" } &&
            _entry.GetOperation() == IFileEntry.LegacyTaskList && _user.Id is Guid actor && _entry.GetActor() == actor)
        {
            // Read job status from the database while the thumbnail worker cannot reach its disk.
            return invocation.ProceedAsync();
        }
        var operation = _entry.GetOperation();
        // Internal preview uses its own single-purpose ticket.
        if (invocation.TargetObject is IPreviewAppService && name == nameof(IPreviewAppService.SourceAsync))
            return invocation.ProceedAsync();
        var expected = invocation.TargetObject switch
        {
            Nexus.File.Assistant.IAssistantFileAppService => Nexus.File.Assistant.IAssistantFileRequest.Operation(name),
            Nexus.File.FileReads.IFileReadAppService when name is "CurrentAsync" or "CheckAsync" or "ContentAsync" or "MetadataAsync" or "LinesAsync" or "PageAsync" or "DownloadAsync"
                => "FileRead." + name[..^5],
            Nexus.File.VersionGrants.IVersionGrantAppService when name is "CurrentAsync" or "VersionsAsync" or "LaunchAsync"
                => "File.Qa." + name[..^5],
            Nexus.File.VersionGrants.IVersionGrantAppService when name is "GrantServiceAsync" or "RevokeServiceAsync" or
                "SourcesAsync" or "RemainingAsync" or "RevokeAllAsync" or "GrantAllAsync" or "ListAsync" or "CreateAsync" or "RevokeAsync"
                => "File.VersionGrant." + name[..^5],
            Nexus.File.VersionGrants.IVersionGrantAppService when name is "QaAsync" or "DownloadAsync" or "PreviewAsync" or "IndexAsync"
                => "File.Eligibility." + name[..^5],
            Nexus.File.FileReads.IRetirementAppService when name == "RetirementAsync" => "FileRead.Retirement",
            Nexus.File.FileReads.IIndexScopeAppService when name is "RevisionAsync" or "MembersAsync" => "FileRead." + name[..^5],
            Nexus.File.FileReads.IIndexReadAppService when name is "MetadataAsync" or "ContentAsync" => "FileRead.Index" + name[..^5],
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
