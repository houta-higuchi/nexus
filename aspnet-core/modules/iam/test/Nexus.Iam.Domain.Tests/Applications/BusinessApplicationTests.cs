using Nexus.Iam.Applications;
using Xunit;

namespace Nexus.Iam.Domain.Tests.Applications;

public sealed class BusinessApplicationTests
{
    public BusinessApplicationTests()
    {
    }

    [Fact]
    public void Application_equality_includes_all_five_fields()
    {
        var original = new BusinessApplication("Desk", "Desk", "https://desk.test", true);
        var copy = new BusinessApplication("Desk", "Desk", "https://desk.test", true);
        Assert.Equal(original, copy);
        Assert.Equal(original.GetHashCode(), copy.GetHashCode());
        Assert.NotEqual(original, new BusinessApplication("File", "Desk", "https://desk.test", true));
        Assert.NotEqual(original, new BusinessApplication("Desk", "Office", "https://desk.test", true));
        Assert.NotEqual(original, new BusinessApplication("Desk", "Desk", "https://new.test", true));
        Assert.NotEqual(original, new BusinessApplication("Desk", "Desk", "https://desk.test", false));
        Assert.NotEqual(original, new BusinessApplication("Desk", "Desk", "https://desk.test", true, "/icons/desk.svg"));
    }
}
