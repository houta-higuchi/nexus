using Nexus.Iam.Auditing;
using Volo.Abp.Uow;

namespace Nexus.Iam.HttpApi.Host.BackgroundServices;

internal sealed class AuditCleanupJob
{
    private readonly IUnitOfWorkManager units;
    private readonly ISecurityHistoryAppService history;
    private readonly TimeProvider clock;
    private readonly IConfiguration configuration;

    public AuditCleanupJob(IUnitOfWorkManager units, ISecurityHistoryAppService history, TimeProvider clock,
        IConfiguration configuration)
    {
        this.units = units;
        this.history = history;
        this.clock = clock;
        this.configuration = configuration;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        // 在进入 ABP 审计拦截器前检查绑定。转换异常会包含原值，默认值和正数校验仍由应用服务负责。
        try
        {
            _ = configuration.GetValue<int>("Audit:RetentionDays");
        }
        catch (InvalidOperationException ex) when (ex.InnerException is ArgumentException or FormatException or OverflowException)
        {
            throw new InvalidOperationException("Audit:RetentionDays must be an integer");
        }

        using var unit = units.Begin();
        await history.PurgeAsync(clock.GetUtcNow().UtcDateTime, ct);
        await unit.CompleteAsync(ct);
    }
}
