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
    public void Scoped_and_position_grants_cannot_expose_the_global_mandatory_policy_permission()
    {
        const string feature = "IAM.MandatoryPolicies";
        var org = Guid.NewGuid();
        var access = new RoleScope("IAM.Access", null, "", "", "");
        var scoped = new RoleScope(feature, org, "", "", "");
        var global = new RoleScope(feature, null, "", "", "");
        Assert.DoesNotContain(feature, RoleScope.Features([access, scoped], null).Keys);
        Assert.DoesNotContain(feature, RoleScope.Features([access, scoped], org).Keys);
        Assert.Contains(feature, RoleScope.Features([access, global], null).Keys);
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
