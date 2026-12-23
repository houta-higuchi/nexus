using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.TestBase.Timing;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Sessions;

public class SessionCreationTests
{
    public SessionCreationTests()
    {
    }

    [Fact]
    public async Task Login_uses_the_replacement_UTC_clock_for_both_the_session_and_the_audit_eventAsync()
    {
        var clock = new TestClock();
        await using var fixture = new AdminFixture();
        await fixture.StartAsync(clock);
        clock.Elapsed = TimeSpan.FromMinutes(1);
        var expected = clock.GetUtcNow();
        using var api = (await fixture.LoginAsync()).Api;
        await fixture.GrantAsync("IAM.Sessions", "IAM.Audit");

        var sessions = await api.GetFromJsonAsync<JsonElement>("/api/iam/sessions");
        var session = Assert.Single(sessions.GetProperty("items").EnumerateArray());
        Assert.Equal("未知设备 · 浏览器", session.GetProperty("device").GetString());
        Assert.Equal(4, session.GetProperty("id").GetGuid().Version);
        var createdAt = session.GetProperty("createdAt").GetDateTimeOffset();
        Assert.Equal(expected, createdAt);
        Assert.Equal(TimeSpan.Zero, createdAt.Offset);

        var audit = await api.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        var login = Assert.Single(audit!, row => row.GetProperty("action").GetString() == "Success");
        Assert.Equal("未知", login.GetProperty("device").GetString());
        Assert.Equal(expected.UtcDateTime, login.GetProperty("time").GetDateTime());
        Assert.Equal(DateTimeKind.Utc, login.GetProperty("time").GetDateTime().Kind);
    }
}
