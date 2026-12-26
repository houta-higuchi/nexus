using System.ComponentModel.DataAnnotations;
using Nexus.Iam.Explanations;
using Nexus.Iam.Manifests;
using System.Text.Json;
using Nexus.Iam.Machines;
using Nexus.Iam.Applications;
using Nexus.Iam.Auditing;
using Nexus.Iam.Authentication;
using Nexus.Iam.Registration;
using Nexus.Iam.Roles;
using Nexus.Iam.Sessions;
using Nexus.Iam.Users;
using Volo.Abp.Application.Services;
using Xunit;

namespace Nexus.Iam.Application.Tests.Contracts;

public class ApplicationContractsTests
{
    public ApplicationContractsTests()
    {
    }

    [Fact]
    public void Invalid_management_inputs_fail_contract_validation()
    {
        var invalid = new object[]
        {
            new SetDelegationInput([], [], [], [], [], [], DateTimeOffset.UnixEpoch, null, 0),
            new UpdateMachineInput(1, new Guid[101], true),
            new CreateMachineInput("test", "service", "test", "IAM", new Guid[101], true),
            new BatchOverrideInput("r1", [], null, true, default),
            new UpdateMandatoryPolicyInput(null, "x", Guid.NewGuid(), 1),
            new ExplainPermissionInput(Guid.NewGuid(), "IAM", "x", "x", null, null, new string('x', 257)),
            new SimulationInput(Guid.NewGuid(), "IAM", null!, new ExplainPermissionInput[21]),
            new CommitSimulationInput(null!, " ")
        };
        foreach (var input in invalid)
            Assert.False(Validator.TryValidateObject(input, new ValidationContext(input), null, true), input.GetType().Name);
    }

    [Fact]
    public void Factory_organization_is_accepted_only_during_machine_registration()
    {
        var factory = Guid.NewGuid();
        var create = JsonSerializer.Serialize(new
        {
            name = "一厂网关", kind = "factoryGateway", clientId = "gateway", application = "IAM",
            enabled = true, roleIds = Array.Empty<Guid>(), organizationId = factory
        });
        var update = JsonSerializer.Serialize(new
        {
            version = 1, enabled = true, roleIds = Array.Empty<Guid>(), organizationId = factory
        });
        var registration = JsonSerializer.Deserialize<CreateMachineInput>(create, JsonSerializerOptions.Web);
        Assert.Equal(factory, registration!.OrganizationId);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<UpdateMachineInput>(update, JsonSerializerOptions.Web));
    }

    [Fact]
    public void Trusted_host_contracts_and_their_implementations_disable_remote_publication()
    {
        var local = new[] { typeof(ILoginAppService), typeof(ISessionLifecycleAppService),
            typeof(IProfileAppService), typeof(ISecurityHistoryAppService) };
        foreach (var contract in local)
        {
            var service = Assert.Single(typeof(LoginAppService).Assembly.GetTypes(), contract.IsAssignableFrom);
            foreach (var type in new[] { contract, service })
            {
                var attribute = Assert.Single(type.GetCustomAttributes(typeof(Volo.Abp.RemoteServiceAttribute), false));
                Assert.False(((Volo.Abp.RemoteServiceAttribute)attribute).IsEnabled);
            }
        }
    }

    [Fact]
    public void Domain_rules_are_isolated_from_application_contracts()
    {
        var managers = new[] { typeof(LoginManager), typeof(SessionManager), typeof(UserAccountManager),
            typeof(RoleManager), typeof(ClientAccessManager), typeof(ApplicationManager) };
        foreach (var manager in managers)
        {
            Assert.Equal(typeof(UnifiedSession).Assembly, manager.Assembly);
            Assert.True(typeof(Volo.Abp.Domain.Services.IDomainService).IsAssignableFrom(manager));
        }
        Assert.DoesNotContain(typeof(UnifiedSession).Assembly.GetReferencedAssemblies(),
            name => name.Name?.StartsWith("Nexus.Iam.Application", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void Every_application_contract_has_one_interceptable_implementation()
    {
        var services = typeof(UserAppService).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && typeof(ApplicationService).IsAssignableFrom(t)).ToArray();
        var contracts = typeof(IUserAppService).Assembly.GetTypes()
            .Where(t => t.IsInterface && typeof(IApplicationService).IsAssignableFrom(t)).ToArray();
        Assert.NotEmpty(contracts);
        Assert.Equal(contracts.Length, services.Length);
        foreach (var contract in contracts)
        {
            var implementation = Assert.Single(services, contract.IsAssignableFrom);
            Assert.All(implementation.GetInterfaceMap(contract).TargetMethods, m =>
                Assert.True(m.IsVirtual && !m.IsFinal, m.ToString()));
        }
    }
}
