using Nexus.BackgroundWorkers.Scheduling;
using Nexus.Iam.Auditing;

namespace Nexus.Iam.HttpApi.Host.BackgroundServices;

internal sealed class AuditCleanupJob : IPeriodicJob
{
    private readonly ISecurityHistoryAppService history;
    private readonly IConfiguration configuration;

    public AuditCleanupJob(ISecurityHistoryAppService history, IConfiguration configuration)
    {
        this.history = history;
        this.configuration = configuration;
    }

    public Task RunAsync(DateTimeOffset utcNow, CancellationToken cancellationToken)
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

        return history.PurgeAsync(utcNow.UtcDateTime, cancellationToken);
    }
}
