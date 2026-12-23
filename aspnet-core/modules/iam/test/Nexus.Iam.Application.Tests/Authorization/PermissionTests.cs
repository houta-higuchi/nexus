using Nexus.Iam.Authorization;
using Xunit;

namespace Nexus.Iam.Application.Tests.Authorization;

public class PermissionTests
{
    public PermissionTests()
    {
    }

    [Fact]
    public void Application_access_does_not_require_a_compiled_in_feature_permission()
    {
        var effective = ApplicationAccess.ForApplication("Desk", ["Desk.Access", "Desk.Unknown", "IAM.Users"]);
        Assert.Equal("Desk.Access", Assert.Single(effective));
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(false, "IAM.Users")]
    [InlineData(false, "IAM.Access")]
    [InlineData(false, "File.Access,IAM.Users")]
    [InlineData(true, "IAM.Access,IAM.Users,IAM.Users")]
    public void Application_and_operation_are_both_required(bool allowed, string permissions)
    {
        var effective = ApplicationAccess.ForApplication("IAM", permissions.Split(','));
        Assert.Equal(allowed, effective.Contains("IAM.Users"));
    }
}
