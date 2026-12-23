using Nexus.Iam.Authentication;
using Volo.Abp.Identity;
using Xunit;

namespace Nexus.Iam.Domain.Tests.Authentication;

public class PasswordPolicyTests
{
    public PasswordPolicyTests()
    {
    }

    [Fact]
    public async Task Accepts_inclusive_bounds_but_rejects_common_passwords()
    {
        var policy = new PasswordPolicy();
        var user = new IdentityUser(Guid.NewGuid(), "reader", "reader@example.org");
        async Task<bool> Accepts(string value) =>
            (await policy.ValidateAsync(null!, user, value)).Succeeded;

        const string lower = "winter dawn dew";
        var upper = string.Concat(Enumerable.Repeat("pale maple leaf ", 7)) + "azure green tree";
        Assert.False(await Accepts(lower[..14]));
        Assert.True(await Accepts(lower));
        Assert.True(await Accepts(upper));
        Assert.False(await Accepts(upper + "x"));
        Assert.False(await Accepts("Password123456789"));
        Assert.False(await Accepts("123456789012345"));
    }
}
