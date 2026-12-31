using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Auditing;
using Nexus.Iam.Roles;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;

namespace Nexus.Iam.EntityFrameworkCore.Auditing;

public sealed class EfCoreSecurityLogRepository : ISecurityLogRepository, ITransientDependency
{
    private readonly IDbContextProvider<IamDbContext> databases;

    public EfCoreSecurityLogRepository(IDbContextProvider<IamDbContext> databases)
    {
        this.databases = databases;
    }

    private static IQueryable<IdentitySecurityLog> Events(IamDbContext db) =>
        db.Set<IdentitySecurityLog>().AsNoTracking()
            .Where(x => x.Identity == "Nexus" || x.Identity == "Nexus.DbMigrator");

    public async Task PurgeAsync(DateTime cutoff, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        await Events(db).Where(x => x.CreationTime < cutoff).ExecuteDeleteAsync(ct);
    }

    public async Task<List<IdentitySecurityLog>> RecentAsync(Guid owner, string[] actions, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await Events(db).Where(x => x.UserId == owner && actions.Contains(x.Action!))
            .OrderByDescending(x => x.CreationTime).ThenByDescending(x => x.Id).Take(20).ToListAsync(ct);
    }

    public async Task<List<IdentitySecurityLog>> ListAsync(string? requestId, int page,
        string? decisionId, string? chainRequestId, AdminDelegation? boundary, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var query = Events(db);
        var chain = decisionId != null || chainRequestId != null;
        if (chain)
        {
            // After is a JSON string inside ABP's text ExtraProperties. Parse only delegated events.
            var key = decisionId ?? chainRequestId!;
            query = db.Set<IdentitySecurityLog>().FromSqlInterpolated($"""
                SELECT e.* FROM "AbpSecurityLogs" e
                WHERE e."Id" IN (
                    WITH hops AS MATERIALIZED (
                        SELECT "Id", "TenantId", "CorrelationId",
                            ("ExtraProperties"::jsonb ->> 'After')::jsonb AS detail
                        FROM "AbpSecurityLogs"
                        WHERE "Identity" = 'Nexus' AND "Action" IN ('DelegatedCallAllowed', 'DelegatedCallDenied')
                    )
                    SELECT h."Id" FROM hops h WHERE EXISTS (
                        SELECT 1 FROM hops anchor
                        WHERE anchor."TenantId" IS NOT DISTINCT FROM h."TenantId"
                          AND anchor.detail ->> 'chainId' = h.detail ->> 'chainId'
                          AND CASE WHEN {decisionId != null} THEN anchor.detail ->> 'decisionId'
                                   ELSE anchor."CorrelationId" END = {key}
                    )
                )
                """).AsNoTracking();
        }
        if (boundary != null)
        {
            // Enforce visibility before pagination even on the ordinary, unfiltered audit list.
            var users = boundary.UserIds.Select(id => id.ToString("D")).ToArray();
            var applications = boundary.Applications;
            var permitted = db.Database.SqlQuery<Guid>($"""
                SELECT "Id" AS "Value" FROM "AbpSecurityLogs"
                WHERE "Identity" = 'Nexus' AND "Action" IN ('DelegatedCallAllowed', 'DelegatedCallDenied')
                  AND COALESCE("UserId"::text, "UserName") = ANY({users}) AND "ClientId" = ANY({applications})
                  AND CASE WHEN "Action" IN ('DelegatedCallAllowed', 'DelegatedCallDenied')
                           THEN ("ExtraProperties"::jsonb ->> 'After')::jsonb ->> 'source' END = ANY({applications})
                """);
            query = query.Where(x => x.Action != "DelegatedCallAllowed" && x.Action != "DelegatedCallDenied" ||
                permitted.Contains(x.Id));
        }
        if (!string.IsNullOrEmpty(requestId)) query = query.Where(x => x.CorrelationId == requestId);
        var ordered = chain ? query.OrderBy(x => x.CreationTime).ThenBy(x => x.Id) :
            query.OrderByDescending(x => x.CreationTime).ThenByDescending(x => x.Id);
        return await ordered.Skip((page - 1) * 20).Take(20).ToListAsync(ct);
    }
}
