using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;

namespace Nexus.Iam;

public sealed record AuditRow(Guid Id, DateTime Time, Guid? ActorId, string? Actor, string? Target, string? Application,
    string? Ip, string Device, string? Action, string Result, string? RequestId);

public sealed record RecentLogin(DateTime Time, string Application, string? Ip, string Device, string Result);

public sealed class SecurityHistory(AdminAccess authorization, IDbContextProvider<IamDbContext> databases, IConfiguration configuration) : ITransientDependency
{
    private static IQueryable<IdentitySecurityLog> Events(IamDbContext db) =>
        db.Set<IdentitySecurityLog>().AsNoTracking()
            .Where(x => x.Identity == "Nexus" || x.Identity == "Nexus.DbMigrator");

    public async Task PurgeAsync(DateTime utcNow, CancellationToken ct)
    {
        var days = configuration.GetValue("Audit:RetentionDays", 90);
        if (days < 1) throw new InvalidOperationException("Audit:RetentionDays must be positive");
        var cutoff = utcNow.AddDays(-days);
        await Events(await databases.GetDbContextAsync()).Where(x => x.CreationTime < cutoff).ExecuteDeleteAsync(ct);
    }

    private static string Result(string? action) => action switch
    {
        "UnknownUser" or "Disabled" or "Locked" or "BadPassword" or "InvalidTotp" => "失败",
        "AccessDenied" or "SessionQueryDenied" or "ForceLogoutDenied" or "SourceThrottled" or "AccountThrottled" => "拒绝",
        "AdditionalSteps" => "待验证",
        _ => "成功"
    };

    public static string? BrowserName(string? browser) =>
        new[] { "Edg", "Firefox", "Chrome", "Safari" }.FirstOrDefault(
            name => browser?.Contains(name + "/", StringComparison.OrdinalIgnoreCase) == true) switch
        {
            "Edg" => "Edge",
            var name => name
        };

    private static string Device(string? browser) => BrowserName(browser) ?? "未知";

    private static readonly string[] LoginActions =
        ["Success", "BadPassword", "Locked", "Disabled", "AccessDenied", "InvalidTotp"];

    public async Task<List<RecentLogin>> RecentAsync(Guid owner, CancellationToken ct) =>
        await Events(await databases.GetDbContextAsync())
            .Where(x => x.UserId == owner && LoginActions.Contains(x.Action!))
            .OrderByDescending(x => x.CreationTime).ThenByDescending(x => x.Id).Take(20)
            .Select(x => new RecentLogin(x.CreationTime, x.ClientId ?? "SSO",
                x.ClientIpAddress, Device(x.BrowserInfo), x.Action == "Success" ? "成功" : "失败"))
            .ToListAsync(ct);

    public async Task<List<AuditRow>> ListAsync(string? requestId, int page, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Audit");
        var query = Events(await databases.GetDbContextAsync());
        if (!string.IsNullOrEmpty(requestId)) query = query.Where(x => x.CorrelationId == requestId);
        return await query.OrderByDescending(x => x.CreationTime).ThenByDescending(x => x.Id)
            .Skip((page - 1) * 20).Take(20)
            .Select(x => new AuditRow(x.Id, x.CreationTime, x.UserId,
                x.UserId == null ? x.UserName : x.UserId.ToString(), x.UserName, x.ClientId ?? (x.Identity == "Nexus.DbMigrator" ? "IAM" : "SSO"),
                x.ClientIpAddress, Device(x.BrowserInfo), x.Action, Result(x.Action), x.CorrelationId))
            .ToListAsync(ct);
    }
}
