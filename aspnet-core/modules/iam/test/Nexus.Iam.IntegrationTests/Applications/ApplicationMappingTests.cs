using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.Applications;
using Nexus.Iam.Authentication;
using Nexus.Iam.TestBase.Fixtures;
using Volo.Abp.ObjectMapping;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Applications;

public class ApplicationMappingTests
{
    public ApplicationMappingTests()
    {
    }

    [Fact]
    public Task Iam_module_maps_business_application_to_summary_and_login_target()
    {
        return ModuleFixture.RunAsync<NexusIamIntegrationTestsModule>(services =>
        {
            var mapper = services.GetRequiredService<IObjectMapper<NexusIamApplicationModule>>();
            var source = new BusinessApplication("DESK", "Desk", "https://desk.example", true);

            var summary = mapper.Map<BusinessApplication, ApplicationSummaryDto>(source);
            var login = mapper.Map<BusinessApplication, LoginApplicationDto>(source);

            Assert.Equal("DESK", login.Code);
            Assert.True(login.Enabled);
            Assert.Equal("DESK", summary.Code);
            Assert.Equal("https://desk.example", summary.Home);
            return Task.CompletedTask;
        });
    }
}
