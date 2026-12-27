using Microsoft.Extensions.Logging;
using Nexus.File.Errors;
using Nexus.File.Permissions;
using Nexus.File.Recognition.Authorization;
using Nexus.File.Tags;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Auditing;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using Volo.Abp.Users;

namespace Nexus.File.Recognition;

[RemoteService(false)]
[DisableAuditing]
public class TagProfileAppService : ApplicationService, ITagProfileAppService
{
    private readonly ICurrentUser _user;
    private readonly ITagProfileAuthorization _authorization;
    private readonly ITagRepository _locks;
    private readonly IRepository<Tag, Guid> _tags;
    private readonly IRepository<TagRecognitionProfile, Guid> _profiles;
    private readonly ILogger<TagProfileAppService> _audit;

    public TagProfileAppService(ICurrentUser user, ITagProfileAuthorization authorization, ITagRepository locks,
        IRepository<Tag, Guid> tags, IRepository<TagRecognitionProfile, Guid> profiles,
        ILogger<TagProfileAppService> audit)
    {
        _user = user;
        _authorization = authorization;
        _locks = locks;
        _tags = tags;
        _profiles = profiles;
        _audit = audit;
    }

    public virtual async Task<TagProfileDto> GetAsync(Guid tagId, CancellationToken ct)
    {
        var access = await RequireGrantAsync(tagId, false, ct);
        var tag = await _tags.FindAsync(tagId, cancellationToken: ct)
            ?? throw new BusinessException(TagErrorCodes.Missing);
        var profile = await _profiles.FindAsync(tagId, cancellationToken: ct);
        if (profile == null) return new TagProfileDto(tagId, 0, false, null);

        var definition = profile.Definition;
        if (definition.ScopeId != access.ScopeId) throw Denied(tagId, false);
        return new TagProfileDto(tagId, profile.Revision, tag.IsEnabled && !tag.MergeSource && definition.Enabled,
            new TagDefinitionDto(definition.Meaning, definition.Aliases, definition.Exclusions, definition.PositiveExamples,
                definition.NegativeExamples, definition.Pattern, definition.Cardinality, definition.AllowNewValues,
                definition.UpdatePolicy, definition.ScopeId, definition.Enabled));
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task<long> SaveAsync(Guid tagId, SaveTagProfileInput input, CancellationToken ct)
    {
        var access = await RequireGrantAsync(tagId, true, ct);
        var details = input?.Definition ?? throw new BusinessException(TagProfileErrorCodes.Invalid);
        if (details.ScopeId != access.ScopeId) throw Denied(tagId, true);

        var definition = new TagRecognitionDefinition(details.Meaning, details.Aliases, details.Exclusions,
            details.PositiveExamples, details.NegativeExamples, details.Pattern, details.Cardinality,
            details.AllowNewValues, details.UpdatePolicy, details.ScopeId, details.Enabled);
        // Serialize first saves as well as edits with tag lifecycle changes.
        var tag = await _locks.LockAsync(tagId, ct);
        var profile = await _profiles.FindAsync(tagId, cancellationToken: ct);
        if (profile == null)
        {
            profile = new TagRecognitionProfile(tag, definition, input.Revision);
            await _profiles.InsertAsync(profile, cancellationToken: ct);
        }
        else
        {
            if (profile.Definition.ScopeId != access.ScopeId) throw Denied(tagId, true);
            profile.Revise(tag, definition, input.Revision);
        }

        _audit.LogInformation("TagProfile Save accepted {Actor} {TagId} {Revision}", _user.Id, tagId, profile.Revision);
        return profile.Revision;
    }

    private async Task<TagProfileGrant> RequireGrantAsync(Guid tagId, bool write, CancellationToken ct)
    {
        TagProfileGrant? grant;
        try
        {
            _user.RequireFileAccess();
            grant = await _authorization.ResolveAsync(_user.GetId(), tagId, ct);
        }
        catch (Exception error) when (error is AbpAuthorizationException or TimeoutException or HttpRequestException ||
            error is OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw Denied(tagId, write);
        }
        if (grant == null || !grant.ReadAllFields || write && !grant.WriteAllFields)
            throw Denied(tagId, write);
        return grant;
    }

    private AbpAuthorizationException Denied(Guid tagId, bool write)
    {
        _audit.LogWarning("TagProfile {Operation} denied {Actor} {TagId}", write ? "Save" : "Read", _user.Id, tagId);
        return new AbpAuthorizationException();
    }
}
