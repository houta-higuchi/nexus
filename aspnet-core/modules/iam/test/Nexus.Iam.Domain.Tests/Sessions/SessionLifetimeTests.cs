using Nexus.Iam.Sessions;
using Xunit;

namespace Nexus.Iam.Domain.Tests.Sessions;

public class SessionLifetimeTests
{
    public SessionLifetimeTests()
    {
    }

    [Fact]
    public void Both_deadlines_are_exclusive()
    {
        var now = DateTimeOffset.UnixEpoch;
        var session = new UnifiedSession(Guid.NewGuid(), Guid.NewGuid(), now, now, null);
        Assert.False(session.IsExpired(now.AddMinutes(30).AddTicks(-1)));
        Assert.True(session.IsExpired(now.AddMinutes(30)));
        session = session.Touch(now.AddHours(8).AddMinutes(-1));
        Assert.False(session.IsExpired(now.AddHours(8).AddTicks(-1)));
        Assert.True(session.IsExpired(now.AddHours(8)));
    }
}
