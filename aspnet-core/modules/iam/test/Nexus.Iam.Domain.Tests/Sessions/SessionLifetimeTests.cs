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

    [Fact]
    public void Touch_and_end_return_new_versions_without_mutating_the_previous_session()
    {
        var start = DateTimeOffset.UnixEpoch;
        var initial = new UnifiedSession(Guid.NewGuid(), Guid.NewGuid(), start, start, null, "Desk");
        var active = initial.Touch(start.AddMinutes(10));
        var ended = active.End(start.AddMinutes(15));

        Assert.NotSame(initial, active);
        Assert.NotSame(active, ended);
        Assert.Equal(start, initial.LastActivityAt);
        Assert.Null(initial.EndedAt);
        Assert.Equal(start.AddMinutes(10), active.LastActivityAt);
        Assert.Null(active.EndedAt);
        Assert.Equal(start.AddMinutes(10), ended.LastActivityAt);
        Assert.Equal(start.AddMinutes(15), ended.EndedAt);
        Assert.Equal(initial.Id, ended.Id);
        Assert.Equal(initial.UserId, ended.UserId);
        Assert.Equal(start, ended.CreatedAt);
        Assert.Equal("Desk", ended.Device);
    }
}
