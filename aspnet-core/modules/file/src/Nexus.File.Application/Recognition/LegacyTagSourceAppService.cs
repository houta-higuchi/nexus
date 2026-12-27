using Microsoft.Extensions.Logging;
using Nexus.File.Permissions;
using Nexus.File.Recognition.Authorization;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Authorization;
using Volo.Abp.Tracing;
using Volo.Abp.Users;

namespace Nexus.File.Recognition;

[RemoteService(false)]
public class LegacyTagSourceAppService : ApplicationService, ILegacyTagSourceAppService
{
    private readonly ICurrentUser _user;
    private readonly ILegacyTagSourceGrant[] _grants;
    private readonly ILegacyTagSourceRepository _sources;
    private readonly ILogger<LegacyTagSourceAppService> _log;
    private readonly ICorrelationIdProvider _correlations;

    public LegacyTagSourceAppService(ICurrentUser user, IEnumerable<ILegacyTagSourceGrant> grants,
        ILegacyTagSourceRepository sources, ILogger<LegacyTagSourceAppService> log, ICorrelationIdProvider correlations)
    {
        _user = user;
        _grants = grants.ToArray();
        _sources = sources;
        _log = log;
        _correlations = correlations;
    }

    public virtual async Task<LegacyTagSourceDto?> GetAsync(Guid fileId, Guid versionId, long tagRevision, Guid tagId,
        Guid? tagValueId, CancellationToken ct)
    {
        var outcome = "Denied";
        try
        {
            _user.RequireFileAccess();
            if (_grants.Length != 1 ||
                !await _grants[0].CanReadAsync(_user.Id!.Value, fileId, versionId, tagId, tagValueId, ct))
                throw new AbpAuthorizationException();

            outcome = "Unavailable";
            var active = await _sources.IsActiveAsync(fileId, versionId, tagRevision, tagId, tagValueId, ct);
            outcome = "Allowed";
            return active ? new LegacyTagSourceDto() : null;
        }
        catch (HttpRequestException)
        {
            outcome = "Unavailable";
            throw new AbpAuthorizationException();
        }
        finally
        {
            _log.LogInformation("Legacy tag source read {Outcome} actor {Actor} file {FileId} version {VersionId} correlation {CorrelationId}",
                outcome, _user.Id, fileId, versionId, _correlations.Get());
        }
    }
}
