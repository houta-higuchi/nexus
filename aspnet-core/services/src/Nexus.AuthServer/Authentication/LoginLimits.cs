using System.Threading.RateLimiting;

namespace Nexus.AuthServer.Authentication;

internal sealed class LoginLimits : IDisposable
{
    public LoginLimits()
    {
    }

    private static PartitionedRateLimiter<string> Limit(int permits) =>
        PartitionedRateLimiter.Create<string, string>(key =>
            RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permits, Window = TimeSpan.FromMinutes(1)
            }));

    private readonly PartitionedRateLimiter<string> sources = Limit(30);
    private readonly PartitionedRateLimiter<string> accounts = Limit(15);

    public string? Check(string? address, string name)
    {
        using var source = sources.AttemptAcquire(address ?? "unknown");
        if (!source.IsAcquired) return "SourceThrottled";
        using var account = accounts.AttemptAcquire(name.Normalize().ToUpperInvariant());
        return account.IsAcquired ? null : "AccountThrottled";
    }

    public void Dispose()
    {
        sources.Dispose();
        accounts.Dispose();
    }
}
