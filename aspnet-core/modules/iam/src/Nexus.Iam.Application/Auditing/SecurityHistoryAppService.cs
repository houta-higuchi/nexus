using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Nexus.Core.Browsers;
using Nexus.Iam.Authorization;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Identity;

namespace Nexus.Iam.Auditing;

[RemoteService(false)]
public class SecurityHistoryAppService : ApplicationService, ISecurityHistoryAppService
{
    private readonly IAdminOperationAccess authorization;
    private readonly ISecurityLogRepository logs;
    private readonly IConfiguration configuration;
    private readonly DelegationAccess delegation;

    public SecurityHistoryAppService(
        IAdminOperationAccess authorization,
        ISecurityLogRepository logs,
        IConfiguration configuration, DelegationAccess delegation)
    {
        this.authorization = authorization;
        this.delegation = delegation;
        this.logs = logs;
        this.configuration = configuration;
    }

    public virtual async Task PurgeAsync(DateTime utcNow, CancellationToken ct)
    {
        var days = configuration.GetValue("Audit:RetentionDays", 90);
        if (days < 1) throw new InvalidOperationException("Audit:RetentionDays must be positive");
        var cutoff = utcNow.AddDays(-days);
        await logs.PurgeAsync(cutoff, ct);
    }

    private static string Result(string? action) => action switch
    {
        "DelegatedCallDenied" => "拒绝",
        "ApiDenied" or "DelegationDenied" or "TaskDenied" or "MachineDenied" or "ManifestDenied" => "拒绝",
        "ManifestInvalid" or "ManifestConflict" => "失败",
        "UnknownUser" or "Disabled" or "Locked" or "BadPassword" or "InvalidTotp" => "失败",
        "AccessDenied" or "SessionQueryDenied" or "ForceLogoutDenied" or "SourceThrottled" or "AccountThrottled" => "拒绝",
        "AdditionalSteps" => "待验证",
        _ => "成功"
    };

    private static string Device(string? browser) => BrowserInfo.BrowserName(browser) ?? "未知";

    private static readonly string[] LoginActions =
        new string[] { "Success", "BadPassword", "Locked", "Disabled", "AccessDenied", "InvalidTotp" };

    public virtual async Task<List<RecentLoginDto>> RecentAsync(Guid owner, CancellationToken ct)
    {
        authorization.RequireOwner(owner);
        return (await logs.RecentAsync(owner, LoginActions, ct))
            .Select(x => new RecentLoginDto(x.CreationTime, x.ClientId ?? "SSO",
                x.ClientIpAddress, Device(x.BrowserInfo), x.Action == "Success" ? "成功" : "失败"))
            .ToList();
    }

    public virtual async Task<List<AuditRowDto>> ListAsync(string? requestId, int page, CancellationToken ct,
        string? decisionId = null, string? chainRequestId = null)
    {
        await authorization.RequireOperationAsync<IAuditAppService>(ct, operation: nameof(IAuditAppService.GetListAsync));
        var boundary = await delegation.CurrentAsync(ct);
        return (await logs.ListAsync(requestId, page, decisionId, chainRequestId, boundary, ct))
            .Select(x =>
            {
                if (x.Action is "DelegatedCallAllowed" or "DelegatedCallDenied")
                    return DelegatedCall(x, boundary != null);
                // Only allow-listed events have safe detail projections.
                var visible = x.Action is "IamMigration" or "AdminDelegationChanged" or "TaskAllowed" or "TaskDenied" or "MachineAllowed" or "MachineDenied" or "MachineCreated" or "MachineChanged" or
                    "MandatoryPolicyChanged" or "DataPolicyChanged" or "RoleFeaturesChanged" or "OrganizationCreated" or "OrganizationMoved" or
                    "PositionCreated" or "PositionRolesChanged" or "PositionDisabled" or
                    "OrganizationDisabled" or "UserMembershipChanged" or "ScopedRoleGranted" or "ScopedRoleRevoked";
                string? Detail(string key) => visible ? x.ExtraProperties.GetValueOrDefault(key)?.ToString() : null;
                var target = visible || x.Action?.StartsWith("Manifest", StringComparison.Ordinal) == true
                    ? x.ExtraProperties.GetValueOrDefault("TargetId")?.ToString() : x.UserName;
                return new AuditRowDto(x.Id, x.CreationTime, x.UserId,
                    x.UserId == null ? x.UserName : x.UserId.ToString(), target,
                    x.ClientId ?? (x.Identity == "Nexus.DbMigrator" ? "IAM" : "SSO"),
                    x.ClientIpAddress, Device(x.BrowserInfo), x.Action, Result(x.Action), x.CorrelationId,
                    Detail("Before"), Detail("After"));
            })
            .ToList();
    }

    private static AuditRowDto DelegatedCall(IdentitySecurityLog entry, bool restricted)
    {
        var after = entry.ExtraProperties.GetValueOrDefault("After")?.ToString();
        if (after != null)
        {
            var data = JsonSerializer.Deserialize<JsonElement>(after);
            var safe = data.EnumerateObject().Where(p => p.Name is
                "chainId" or "decisionId" or "source" or "sourceOperation" or "sourceRevision" or
                "application" or "operation" or "revision" or "authorizationVersion" or "result" ||
                !restricted && p.Name is "executor" or "machine" or "clientId" or "sourceApi" or "api" or
                    "resource" or "purpose" or "snapshot");
            after = JsonSerializer.Serialize(safe.ToDictionary(p => p.Name, p => p.Value));
        }
        return new AuditRowDto(entry.Id, entry.CreationTime, entry.UserId, entry.UserId?.ToString() ?? entry.UserName,
            entry.ExtraProperties.GetValueOrDefault("TargetId")?.ToString(), entry.ClientId,
            null, "未知", entry.Action, Result(entry.Action), entry.CorrelationId, after: after);
    }
}
