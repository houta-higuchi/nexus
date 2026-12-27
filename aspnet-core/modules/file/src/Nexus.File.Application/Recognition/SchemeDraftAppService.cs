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
public class SchemeDraftAppService : ApplicationService, ISchemeDraftAppService
{
    private readonly ISchemeDraftRepository _locks;
    private readonly ITagRepository _tags;
    private readonly IRepository<TagRecognitionProfile, Guid> _profiles;
    private readonly ICurrentUser _user;
    private readonly ISchemeDraftAuthorization _authorization;
    private readonly IRepository<SchemeDraft, Guid> _drafts;
    private readonly ILogger<SchemeDraftAppService> _audit;

    public SchemeDraftAppService(ICurrentUser user, ISchemeDraftAuthorization authorization,
        ISchemeDraftRepository locks, ITagRepository tags, IRepository<TagRecognitionProfile, Guid> profiles,
        IRepository<SchemeDraft, Guid> drafts, ILogger<SchemeDraftAppService> audit)
    {
        _user = user;
        _authorization = authorization;
        _locks = locks;
        _tags = tags;
        _profiles = profiles;
        _drafts = drafts;
        _audit = audit;
    }

    public virtual async Task<SchemeDraftDto> GetAsync(Guid schemeId, CancellationToken ct)
    {
        var grant = await RequireGrantAsync(schemeId, "Read", ct);
        var draft = await FindAsync(schemeId, "Read", grant, ct)
            ?? throw new BusinessException(SchemeDraftErrorCodes.Missing);
        var scheme = draft.Scheme;
        return new SchemeDraftDto(schemeId, draft.Revision, scheme.Name,
            scheme.Rules.Select(rule => new FilenameRuleDto(rule.TagId, rule.Pattern)).ToArray(),
            scheme.Conditions.Required, scheme.Conditions.Any, scheme.Conditions.Excluded);
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task<long> SaveAsync(Guid schemeId, SaveSchemeDraftInput input, CancellationToken ct)
    {
        var grant = await RequireGrantAsync(schemeId, "Save", ct);
        if (!grant.AllowsWrite()) throw Denied(schemeId, "Save");
        var rules = input.Rules.Select(rule => new FilenameRule(rule.TagId, rule.Pattern)).ToArray();
        if (rules.Any(rule => !grant.AllowsTarget(rule.TagId))) throw Denied(schemeId, "Save");
        var advanced = input.Advanced;
        var conditions = advanced == null ? null : new FilenameConditions(advanced.Required, advanced.Any, advanced.Excluded);

        await _locks.LockAsync(schemeId, ct);
        var existing = await FindAsync(schemeId, "Save", grant, ct);
        var scheme = new FilenameScheme(input.Name, rules,
            conditions ?? existing?.Scheme.Conditions ?? new FilenameConditions([], [], []));
        await RequireTargetsAsync(schemeId, scheme.Rules, "Save", grant, ct);
        var draft = existing;
        if (draft == null)
        {
            draft = new SchemeDraft(schemeId, grant.ScopeId, input.Revision, scheme);
            await _drafts.InsertAsync(draft, cancellationToken: ct);
        }
        else
        {
            draft.Edit(input.Revision, scheme);
        }

        _audit.LogInformation("SchemeDraft Save accepted {Actor} {SchemeId} {Revision}", _user.Id, schemeId, draft.Revision);
        return draft.Revision;
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task<SchemePreviewDto> PreviewAsync(Guid schemeId, PreviewSchemeInput input, CancellationToken ct)
    {
        var grant = await RequireGrantAsync(schemeId, "Preview", ct);
        if (!grant.AllowsPreview(input.Filename)) throw Denied(schemeId, "Preview");
        await _locks.LockAsync(schemeId, ct);
        var draft = await FindAsync(schemeId, "Preview", grant, ct)
            ?? throw new BusinessException(SchemeDraftErrorCodes.Missing);
        if (input.Revision != draft.Revision) throw new BusinessException(SchemeDraftErrorCodes.Conflict);

        var definitions = await RequireTargetsAsync(schemeId, draft.Scheme.Rules, "Preview", grant, ct);
        var fields = draft.Scheme.Preview(input.Filename, definitions, out var reason);
        _audit.LogInformation("SchemeDraft Preview {Reason} {Actor} {SchemeId} {Revision}",
            reason, _user.Id, schemeId, draft.Revision);
        return new SchemePreviewDto(draft.Revision, reason, fields.Select(field =>
            new FilenameFieldDto(field.TagId, field.Value, field.Offset, field.Reason)).ToArray());
    }

    private async Task<Dictionary<Guid, TagRecognitionDefinition>> RequireTargetsAsync(
        Guid schemeId, IReadOnlyList<FilenameRule> rules, string operation, SchemeDraftGrant grant, CancellationToken ct)
    {
        var definitions = new Dictionary<Guid, TagRecognitionDefinition>();
        foreach (var rule in rules.OrderBy(rule => rule.TagId))
        {
            var tag = await _tags.LockAsync(rule.TagId, ct);
            var profile = await _profiles.FindAsync(rule.TagId, cancellationToken: ct);
            if (profile != null && profile.Definition.ScopeId != grant.ScopeId) throw Denied(schemeId, operation);
            if (profile == null || !profile.Definition.Enabled || tag.Type != "Category" || !tag.IsEnabled || tag.MergeSource)
                throw new BusinessException(SchemeDraftErrorCodes.TargetUnavailable);
            definitions.Add(rule.TagId, profile.Definition);
        }

        return definitions;
    }

    private async Task<SchemeDraft?> FindAsync(Guid schemeId, string operation, SchemeDraftGrant grant, CancellationToken ct)
    {
        var draft = await _drafts.FindAsync(schemeId, cancellationToken: ct);
        if (draft != null && (draft.ScopeId != grant.ScopeId || draft.Scheme.Rules.Any(r => !grant.AllowsTarget(r.TagId))))
            throw Denied(schemeId, operation);
        return draft;
    }

    private async Task<SchemeDraftGrant> RequireGrantAsync(Guid schemeId, string operation, CancellationToken ct)
    {
        SchemeDraftGrant? grant;
        try
        {
            _user.RequireFileAccess();
            grant = await _authorization.ResolveAsync(_user.GetId(), schemeId, ct);
        }
        catch (Exception error) when (error is AbpAuthorizationException or TimeoutException or HttpRequestException ||
            error is OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw Denied(schemeId, operation);
        }
        if (grant == null || !grant.AllowsRead()) throw Denied(schemeId, operation);
        return grant;
    }

    private AbpAuthorizationException Denied(Guid schemeId, string operation)
    {
        _audit.LogWarning("SchemeDraft {Operation} denied {Actor} {SchemeId}", operation, _user.Id, schemeId);
        return new AbpAuthorizationException();
    }
}
