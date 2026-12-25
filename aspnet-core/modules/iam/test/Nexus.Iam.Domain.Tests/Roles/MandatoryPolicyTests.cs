using Nexus.Iam.Roles;
using Volo.Abp;
using Xunit;

namespace Nexus.Iam.Domain.Tests.Roles;

public sealed class MandatoryPolicyTests
{
    public MandatoryPolicyTests()
    {
    }

    [Fact]
    public void Policy_requires_company_level_and_current_version()
    {
        var policy = new MandatoryPolicy(Guid.NewGuid(), "IAM", "Goods", "Product");
        var company = Guid.NewGuid();
        policy.Replace(0, "Clearance", company, 2);
        Assert.Throws<BusinessException>(() => policy.Replace(0, "Clearance", company, 5));
        Assert.Throws<BusinessException>(() => policy.Replace(1, "Clearance", Guid.Empty, 5));
        Assert.Throws<BusinessException>(() => policy.Replace(1, "Clearance", company, -1));
        Assert.Equal(1, policy.Version);
        Assert.Equal(company, policy.CompanyId);
        Assert.Equal(2, policy.MaximumLevel);
    }
}
