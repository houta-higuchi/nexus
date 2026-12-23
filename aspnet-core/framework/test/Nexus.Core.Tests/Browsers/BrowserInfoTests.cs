using Nexus.Core.Browsers;
using Xunit;

namespace Nexus.Core.Tests.Browsers;

public class BrowserInfoTests
{
    public BrowserInfoTests()
    {
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("Example/1.0", null)]
    [InlineData("Chrome/120 Safari/537.36 Edg/120", "Edge")]
    [InlineData("chrome/120 Safari/537.36", "Chrome")]
    [InlineData("Firefox/134", "Firefox")]
    [InlineData("Safari/537.36", "Safari")]
    public void Identifies_the_browser_or_leaves_the_fallback_to_the_caller(string? agent, string? expected)
    {
        Assert.Equal(expected, BrowserInfo.BrowserName(agent));
    }
}
