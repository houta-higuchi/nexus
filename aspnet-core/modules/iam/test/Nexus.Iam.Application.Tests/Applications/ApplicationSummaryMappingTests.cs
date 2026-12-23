using Nexus.Iam.Applications;
using Xunit;

namespace Nexus.Iam.Application.Tests.Applications;

public class ApplicationSummaryMappingTests
{
    public ApplicationSummaryMappingTests()
    {
    }

    [Theory]
    [InlineData(true, "/desk.svg")]
    [InlineData(false, null)]
    public void Summary_keeps_all_application_fields(bool enabled, string? icon)
    {
        var source = new BusinessApplication("DESK", "Desk", "https://desk.example", enabled, icon);

        var summary = new ApplicationSummaryMapper().Map(source);

        Assert.Equal("DESK", summary.Code);
        Assert.Equal("Desk", summary.Name);
        Assert.Equal("https://desk.example", summary.Home);
        Assert.Equal(icon, summary.Icon);
        Assert.Equal(enabled, summary.Enabled);
    }
}
