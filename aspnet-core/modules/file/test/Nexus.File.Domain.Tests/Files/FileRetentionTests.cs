using Nexus.File.Files;
using Xunit;

namespace Nexus.File.Domain.Tests.Files;

public sealed class FileRetentionTests
{
    public FileRetentionTests()
    {
    }

    [Fact]
    public void Deadlines_are_independent_and_run_from_the_corresponding_event()
    {
        var now = new DateTime(2026, 7, 1, 12, 0, 0, DateTimeKind.Utc);
        var policy = new FileRetention();
        Assert.Equal(now.AddDays(-30), policy.DeletedBefore(now));
        Assert.Equal(now.AddDays(-90), policy.FinishedBefore(now));
        Assert.Equal(now.AddDays(-180), policy.PurgedBefore(now));
        Assert.Equal(now.AddHours(-24), policy.UnreferencedBefore(now));
        policy.HistoryDays = 14;
        Assert.Equal(now.AddDays(-14), policy.PurgedBefore(now));
    }
}
