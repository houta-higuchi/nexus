using Microsoft.Extensions.Logging;
using Nexus.File.Errors;
using Nexus.File.Permissions;
using Nexus.File.Recognition.Authorization;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Auditing;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Uow;
using Volo.Abp.Users;

namespace Nexus.File.Recognition;

[RemoteService(false)]
[DisableAuditing]
public class SchemeVersionAppService : ApplicationService, ISchemeVersionAppService
{
    private readonly ICurrentUser _user;
    private readonly ISchemeVersionAuthorization _authorization;
    private readonly ISchemeDraftRepository _locks;
    private readonly SchemeTargetReader _targets;
    private readonly IRepository<SchemeDraft, Guid> _drafts;
    private readonly IRepository<SchemeTrial, Guid> _trials;
    private readonly IRepository<SchemeVersion, Guid> _versions;
    private readonly IGuidGenerator _ids;
    private readonly TimeProvider _clock;
    private readonly ILogger<SchemeVersionAppService> _audit;

    public SchemeVersionAppService(ICurrentUser user, ISchemeVersionAuthorization authorization,
        ISchemeDraftRepository locks, SchemeTargetReader targets, IRepository<SchemeDraft, Guid> drafts,
        IRepository<SchemeTrial, Guid> trials, IRepository<SchemeVersion, Guid> versions,
        IGuidGenerator ids, TimeProvider clock, ILogger<SchemeVersionAppService> audit)
    {
        _user = user;
        _authorization = authorization;
        _locks = locks;
        _targets = targets;
        _drafts = drafts;
        _trials = trials;
        _versions = versions;
        _ids = ids;
        _clock = clock;
        _audit = audit;
    }

    [UnitOfWork(isTransactional: true)]
    public virtual Task<SchemeTrialDto> RunTrialAsync(Guid schemeId, PreviewSchemeInput input, CancellationToken ct) =>
        ExecuteAsync(schemeId, "RunTrial", async (draft, grant) =>
        {
            if (!grant.Access.AllowsWrite() || !grant.Access.AllowsPreview(input.Filename) || grant.MaterialRevision <= 0)
                throw new AbpAuthorizationException();
            if (draft.Revision != input.Revision) throw new BusinessException(SchemeDraftErrorCodes.Conflict);
            var targets = await _targets.LockAsync(draft.Scheme.Rules, draft.ScopeId, ct);
            var snapshot = new SchemeSnapshot(draft.Revision, draft.Scheme, targets);
            var trial = new SchemeTrial(_ids.Create(), draft.Id, snapshot, input.Filename,
                grant.MaterialRevision, grant.ExpiresAt);
            await _trials.InsertAsync(trial, cancellationToken: ct);
            return Map(trial);
        }, ct, input.Revision);

    [UnitOfWork(isTransactional: true)]
    public virtual Task<SchemeTrialDto> GetTrialAsync(Guid schemeId, Guid trialId, CancellationToken ct) =>
        ExecuteAsync(schemeId, "ReadTrial", async (draft, grant) =>
            Map(await RequireTrialAsync(draft, grant, trialId, ct)), ct, trialId: trialId);

    [UnitOfWork(isTransactional: true)]
    public virtual Task<SchemeSelectionDto> GetSelectionAsync(Guid schemeId, CancellationToken ct) =>
        ExecuteAsync(schemeId, "ReadSelection", async (draft, grant) =>
        {
            if (draft.CurrentRevision is long revision)
            {
                var selected = await ReadVersionAsync(draft, revision, grant, ct);
                try
                {
                    await RequireCurrentAsync(selected.Snapshot, draft.ScopeId, ct);
                    grant.RequireOrdinary(selected.Snapshot);
                }
                catch (BusinessException error) when (error.Code is SchemeDraftErrorCodes.TargetUnavailable or
                    SchemeVersionErrorCodes.Conflict or SchemeVersionErrorCodes.QualityUnavailable)
                {
                    // A stale selection must still be stoppable with the correct concurrency token.
                    return new SchemeSelectionDto(draft.SelectionRevision, null, error.Code);
                }
            }
            return Selection(draft);
        }, ct);

    [UnitOfWork(isTransactional: true)]
    public virtual Task<SchemeVersionDto> GetVersionAsync(Guid schemeId, long revision, CancellationToken ct) =>
        ExecuteAsync(schemeId, "ReadVersion", async (draft, grant) =>
        {
            if (!grant.ReadDefinitionHistory) throw new AbpAuthorizationException();
            var version = await ReadVersionAsync(draft, revision, grant, ct);
            var scheme = version.Snapshot.Scheme;
            return new SchemeVersionDto(version.Id, new SchemeDraftDto(schemeId, revision, scheme.Name,
                scheme.Rules.Select(rule => new FilenameRuleDto(rule.TagId, rule.Pattern)).ToArray(),
                scheme.Conditions.Required, scheme.Conditions.Any, scheme.Conditions.Excluded),
                version.Snapshot.Targets.Select(MapProfile).ToArray());
        }, ct, revision);

    [UnitOfWork(isTransactional: true)]
    public virtual Task<SchemeSelectionDto> PublishAsync(Guid schemeId, PublishSchemeInput input, CancellationToken ct) =>
        ExecuteAsync(schemeId, "Publish", async (draft, grant) =>
        {
            await RequireChangeAsync(draft, grant, ct);
            if (input.Revision != draft.Revision) throw new BusinessException(SchemeDraftErrorCodes.Conflict);
            var trial = await RequireTrialAsync(draft, grant, input.TrialId, ct);
            grant.RequireOrdinary(trial.Snapshot);
            if (await _versions.AnyAsync(v => v.SchemeId == schemeId && v.Revision == input.Revision, ct))
                throw new BusinessException(SchemeVersionErrorCodes.Conflict);
            var version = draft.Publish(_ids.Create(), trial, input.SelectionRevision, _user.GetId(), _clock.GetUtcNow().UtcDateTime);
            await _versions.InsertAsync(version, cancellationToken: ct);
            return Selection(draft);
        }, ct, input.Revision, input.TrialId);

    [UnitOfWork(isTransactional: true)]
    public virtual Task<SchemeSelectionDto> RollbackAsync(Guid schemeId, long selectionRevision, long revision, CancellationToken ct) =>
        ExecuteAsync(schemeId, "Rollback", async (draft, grant) =>
        {
            await RequireChangeAsync(draft, grant, ct);
            var version = await ReadVersionAsync(draft, revision, grant, ct);
            await RequireCurrentAsync(version.Snapshot, draft.ScopeId, ct);
            grant.RequireOrdinary(version.Snapshot);
            draft.Select(selectionRevision, version);
            return Selection(draft);
        }, ct, revision);

    [UnitOfWork(isTransactional: true)]
    public virtual Task<SchemeSelectionDto> DisableAsync(Guid schemeId, long selectionRevision, CancellationToken ct) =>
        ExecuteAsync(schemeId, "Disable", async (draft, grant) =>
        {
            await RequireChangeAsync(draft, grant, ct);
            draft.Select(selectionRevision, null);
            return Selection(draft);
        }, ct);

    private async Task RequireChangeAsync(SchemeDraft draft, SchemeVersionGrant grant, CancellationToken ct)
    {
        if (!grant.Access.AllowsWrite()) throw new AbpAuthorizationException();
        if (draft.CurrentRevision is long current)
            await ReadVersionAsync(draft, current, grant, ct);
    }

    private async Task<SchemeVersion> ReadVersionAsync(SchemeDraft draft, long revision, SchemeVersionGrant grant,
        CancellationToken ct)
    {
        var version = await _versions.FindAsync(v => v.SchemeId == draft.Id && v.Revision == revision,
            cancellationToken: ct) ?? throw new BusinessException(SchemeVersionErrorCodes.Missing);
        RequireTargets(version.Snapshot.Scheme, grant);
        return version;
    }

    private static SchemeSelectionDto Selection(SchemeDraft draft) =>
        new SchemeSelectionDto(draft.SelectionRevision, draft.CurrentRevision);

    private static TagProfileDto MapProfile(SchemeTarget target)
    {
        var definition = target.Definition;
        return new TagProfileDto(target.TagId, target.Revision, definition.Enabled,
            new TagDefinitionDto(definition.Meaning, definition.Aliases, definition.Exclusions, definition.PositiveExamples,
                definition.NegativeExamples, definition.Pattern, definition.Cardinality, definition.AllowNewValues,
                definition.UpdatePolicy, definition.ScopeId, definition.Enabled));
    }

    private async Task<SchemeTrial> RequireTrialAsync(SchemeDraft draft, SchemeVersionGrant grant,
        Guid trialId, CancellationToken ct)
    {
        var trial = await _trials.FindAsync(t => t.Id == trialId && t.SchemeId == draft.Id, cancellationToken: ct);
        if (trial == null) throw new BusinessException(SchemeVersionErrorCodes.TrialRequired);
        if (!grant.Access.AllowsPreview(trial.Filename))
            throw new AbpAuthorizationException();
        RequireTargets(trial.Snapshot.Scheme, grant);
        if (trial.ExpiresAt <= _clock.GetUtcNow().UtcDateTime || grant.MaterialRevision != trial.MaterialRevision)
            throw new BusinessException(SchemeVersionErrorCodes.TrialRequired);
        if (trial.Snapshot.Revision != draft.Revision)
            throw new BusinessException(SchemeDraftErrorCodes.Conflict);
        await RequireCurrentAsync(trial.Snapshot, draft.ScopeId, ct);
        return trial;
    }

    private async Task RequireCurrentAsync(SchemeSnapshot snapshot, Guid? scopeId, CancellationToken ct)
    {
        var current = await _targets.LockAsync(snapshot.Scheme.Rules, scopeId, ct);
        if (!current.Select(t => (t.TagId, t.Revision)).SequenceEqual(
            snapshot.Targets.Select(t => (t.TagId, t.Revision))))
            throw new BusinessException(SchemeVersionErrorCodes.Conflict);
    }

    private static void RequireTargets(FilenameScheme scheme, SchemeVersionGrant grant)
    {
        if (scheme.Rules.Any(rule => !grant.Access.AllowsTarget(rule.TagId)))
            throw new AbpAuthorizationException();
    }

    private async Task<T> ExecuteAsync<T>(Guid schemeId, string operation,
        Func<SchemeDraft, SchemeVersionGrant, Task<T>> action, CancellationToken ct,
        long? target = null, Guid? trialId = null)
    {
        try
        {
            _user.RequireFileAccess();
            var grant = await _authorization.ResolveAsync(_user.GetId(), schemeId, operation, ct);
            if (grant == null || !grant.Access.AllowsRead() || grant.ExpiresAt.Kind != DateTimeKind.Utc ||
                grant.ExpiresAt <= _clock.GetUtcNow().UtcDateTime)
                throw new AbpAuthorizationException();
            await _locks.LockAsync(schemeId, ct);
            var draft = await _drafts.FindAsync(schemeId, cancellationToken: ct);
            if (draft == null || draft.ScopeId != grant.Access.ScopeId) throw new AbpAuthorizationException();
            RequireTargets(draft.Scheme, grant);
            var previous = draft.CurrentRevision;
            var selection = draft.SelectionRevision;
            var result = await action(draft, grant);
            if (result is SchemeTrialDto trial)
            {
                trialId = trial.TrialId;
                target = trial.Preview.Revision;
            }
            if (grant.ExpiresAt <= _clock.GetUtcNow().UtcDateTime) throw new AbpAuthorizationException();
            _audit.LogInformation("SchemeVersion {Operation} accepted {Actor} {SchemeId} draft={DraftRevision} target={TargetRevision} " +
                "trial={TrialId} selection={PreviousSelection}->{Selection} current={PreviousRevision}->{CurrentRevision}",
                operation, _user.Id, schemeId, draft.Revision, target, trialId, selection, draft.SelectionRevision,
                previous, draft.CurrentRevision);
            return result;
        }
        catch (BusinessException error)
        {
            _audit.LogWarning("SchemeVersion {Operation} denied {Actor} {SchemeId} {Reason} target={TargetRevision} trial={TrialId}",
                operation, _user.Id, schemeId, error.Code, target, trialId);
            throw;
        }
        catch (Exception error) when (error is AbpAuthorizationException or TimeoutException or HttpRequestException ||
            error is OperationCanceledException && !ct.IsCancellationRequested)
        {
            _audit.LogWarning("SchemeVersion {Operation} denied {Actor} {SchemeId} {Reason}",
                operation, _user.Id, schemeId, error.GetType().Name);
            throw new AbpAuthorizationException();
        }
    }

    private static SchemeTrialDto Map(SchemeTrial trial) => new SchemeTrialDto(trial.Id,
        new SchemePreviewDto(trial.Snapshot.Revision, trial.Reason, trial.Fields.Select(field =>
            new FilenameFieldDto(field.TagId, field.Value, field.Offset, field.Reason)).ToArray()),
        trial.Snapshot.Targets.ToDictionary(t => t.TagId, t => t.Revision), trial.CandidateCount, trial.RejectedCount);
}
