using Nexus.Iam.Applications;
using Nexus.Iam.Authentication;
using Xunit;

namespace Nexus.Iam.Application.Tests.Authentication;

public class LoginApplicationMappingTests
{
    public LoginApplicationMappingTests()
    {
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "/desk.svg")]
    public void Login_application_keeps_display_fields_and_effective_status(bool enabled, string? icon)
    {
        var source = new BusinessApplication("DESK", "Desk", "https://desk.example", enabled, icon);

        var target = new LoginApplicationMapper().Map(source);

        Assert.Equal("DESK", target.Code);
        Assert.Equal("Desk", target.Name);
        Assert.Equal(icon, target.Icon);
        Assert.Equal(enabled, target.Enabled);
    }
}
