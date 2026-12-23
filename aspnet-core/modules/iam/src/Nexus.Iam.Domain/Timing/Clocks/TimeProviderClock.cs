using Microsoft.Extensions.Options;
using Volo.Abp.Timing;

namespace Nexus.Iam.Timing.Clocks;

internal sealed class TimeProviderClock : Clock
{
    private readonly TimeProvider time;

    public TimeProviderClock(
        IOptions<AbpClockOptions> options,
        ICurrentTimezoneProvider currentTimezone,
        ITimezoneProvider timezones,
        TimeProvider time)
        : base(options, currentTimezone, timezones)
    {
        this.time = time;
    }

    public override DateTime Now
    {
        get { return Kind == DateTimeKind.Utc ? time.GetUtcNow().UtcDateTime : base.Now; }
    }
}
