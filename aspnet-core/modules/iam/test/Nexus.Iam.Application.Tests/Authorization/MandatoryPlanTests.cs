using System.Text.Json;
using Nexus.Application.Authorization;
using Nexus.Iam.Authorization;
using Nexus.Iam.Roles;
using Volo.Abp.Authorization;
using Xunit;

namespace Nexus.Iam.Application.Tests.Authorization;

public sealed class MandatoryPlanTests
{
    public MandatoryPlanTests()
    {
    }

    [Fact]
    public void Registered_extension_can_only_narrow_and_any_invalid_binding_invalidates_the_whole_plan()
    {
        var company = Guid.NewGuid();
        var manifest = JsonSerializer.Deserialize<JsonElement>("""
            {"executors":["Even","Legacy"],"resources":[
              {"code":"Product","classification":"controlled"},{"code":"File","classification":"controlled"}],
             "apis":[{"uses":[{"resource":"Product","action":"Read"},{"resource":"File","action":"Edit"}]}]}
            """);
        var product = new MandatoryPolicy(Guid.NewGuid(), "IAM", "Goods", "Product");
        product.Replace(0, "Even", company, 2);
        var file = new MandatoryPolicy(Guid.NewGuid(), "IAM", "Goods", "File");
        var even = new MandatoryExecutor("IAM", "Goods", "Product", "Even", ["Read"], (_, level) => level % 2 == 0);
        var legacy = new MandatoryExecutor("IAM", "Goods", "File", "Legacy", ["Read"], (_, _) => true);
        var plans = new MandatoryPlans([even, legacy]);
        var predicate = plans.Bind("IAM", "Goods", manifest, [product])["Product"].Compile();
        Assert.True(predicate(company, 2));
        Assert.False(predicate(company, 1));
        Assert.False(predicate(company, 4));
        Assert.False(predicate(Guid.NewGuid(), 2));
        Assert.Throws<AbpAuthorizationException>(() => even.Bind(company, null, ["Read"]));
        Assert.Throws<AbpAuthorizationException>(() => even.Bind(null, 1, ["Read"]));
        Assert.Throws<AbpAuthorizationException>(() => plans.Bind("IAM", "Goods", manifest, [product, file]));
        file.Replace(0, "Unknown", company, 1);
        Assert.Throws<AbpAuthorizationException>(() => plans.Bind("IAM", "Goods", manifest, [product, file]));
        file.Replace(1, "Legacy", company, 1);
        Assert.Throws<AbpAuthorizationException>(() => plans.Bind("IAM", "Goods", manifest, [product, file]));
        Assert.DoesNotContain("Legacy", plans.Available("IAM", "Goods", "File", manifest).Keys);
    }
}
