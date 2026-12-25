using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.EntityFrameworkCore;
using Nexus.Iam.HttpApi.Users;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.Permissions;
using Nexus.Iam.Users;
using Nexus.TestBase.Fixtures;
using Volo.Abp.Application.Services;
using Volo.Abp.Modularity;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Architecture;

public class ArchitectureTests
{
    public ArchitectureTests()
    {
    }

    private static readonly Dictionary<string, string[]> RequiredIamLayers = new Dictionary<string, string[]>()
    {
        ["Domain.Shared"] = Array.Empty<string>(),
        ["Domain"] = new string[] { "Domain.Shared" },
        ["Application.Contracts"] = new string[] { "Domain.Shared" },
        ["Application"] = new string[] { "Domain", "Application.Contracts" },
        ["EntityFrameworkCore"] = new string[] { "Domain" },
        ["HttpApi"] = new string[] { "Application.Contracts" }
    };

    [Fact]
    public void Contracts_publish_the_builtin_permission_names_and_definition_provider()
    {
        var contracts = typeof(IUserAppService).Assembly;
        Assert.Same(contracts, typeof(IamPermissions).Assembly);
        Assert.Equal(["IAM.Access", "File.Access", "IAM.Users", "IAM.Roles", "IAM.Applications",
            "IAM.Clients", "IAM.Sessions", "IAM.Audit", "File.Workbench", "IAM.Organizations", "IAM.MandatoryPolicies"], IamPermissions.Names);
        Assert.Single(contracts.GetExportedTypes(), type =>
            type.Namespace == "Nexus.Iam.Permissions" &&
            type.IsSubclassOf(typeof(Volo.Abp.Authorization.Permissions.PermissionDefinitionProvider)));
    }

    [Fact]
    public void Every_management_endpoint_has_a_contract_permission()
    {
        foreach (var controller in typeof(UserController).Assembly.GetExportedTypes()
                     .Where(type => type.IsSubclassOf(typeof(ControllerBase))))
        {
            foreach (var action in controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                         .Where(method => method.GetCustomAttributes<Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute>().Any()))
            {
                Assert.NotNull(OperationPermissionAttribute.FindForImplementation<IApplicationService>(action));
            }
        }
    }

    [Fact]
    public void Iam_still_loads_all_six_layers_with_their_required_dependencies()
    {
        foreach (var (layer, dependencies) in RequiredIamLayers)
        {
            var assembly = Assembly.Load("Nexus.Iam." + layer);
            var module = Assert.Single(assembly.GetExportedTypes(), t => t.IsSubclassOf(typeof(AbpModule)));
            var dependsOn = module.GetCustomAttributes<DependsOnAttribute>()
                .SelectMany(a => a.GetDependedTypes()).Select(t => t.Assembly.GetName().Name!)
                .Where(n => n.StartsWith("Nexus.Iam.", StringComparison.Ordinal));
            Assert.Equal(dependencies.Select(d => "Nexus.Iam." + d).Order(), dependsOn.Order());
        }
    }

    [Fact]
    public async Task Api_description_exposes_the_Iam_contracts_for_client_generation()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var api = fixture.Api();
        var definition = await api.GetStringAsync("/api/abp/api-definition?includeTypes=true");
        using var document = JsonDocument.Parse(definition);
        var descriptions = document.RootElement.GetProperty("modules").EnumerateObject()
            .SelectMany(module => module.Value.GetProperty("controllers").EnumerateObject())
            .Select(controller => controller.Value)
            .Where(controller => controller.GetProperty("type").GetString()!.StartsWith("Nexus.Iam."))
            .ToArray();
        var endpoints = fixture.ApiEndpoints().Where(endpoint =>
            endpoint.RoutePattern.RawText?.StartsWith("api/iam/") == true ||
            endpoint.RoutePattern.RawText?.StartsWith("authorization/v1/") == true).ToArray();
        Assert.Single(endpoints, endpoint => endpoint.RoutePattern.RawText ==
            "authorization/v1/applications/{application}/modules/{module}/manifest" &&
            endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.SequenceEqual(["PUT"]));
        var routes = endpoints.Select(endpoint =>
            (endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Single(), endpoint.RoutePattern.RawText));
        Assert.Equal(endpoints.Length, routes.Distinct().Count());

        var actions = endpoints.Select(endpoint => endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()!)
            .ToArray();
        var expected = new List<MethodInfo>();
        foreach (var contract in typeof(IUserAppService).Assembly.GetTypes()
                     .Where(t => t.IsInterface && typeof(IApplicationService).IsAssignableFrom(t)))
        {
            if (contract.GetCustomAttribute<Volo.Abp.RemoteServiceAttribute>()?.IsEnabled == false)
            {
                Assert.DoesNotContain(contract.FullName!, definition);
                Assert.DoesNotContain(actions, action => contract.IsAssignableFrom(action.ControllerTypeInfo));
                continue;
            }

            Assert.Contains(contract.FullName!, definition);
            var controller = Assert.Single(typeof(UserController).Assembly.GetExportedTypes(), contract.IsAssignableFrom);
            var methods = controller.GetInterfaceMap(contract).TargetMethods;
            expected.AddRange(methods);
            var description = Assert.Single(descriptions, item => item.GetProperty("type").GetString() == controller.FullName);
            var names = description.GetProperty("actions").EnumerateObject()
                .Select(action => action.Value.GetProperty("name").GetString());
            Assert.Equal(methods.Select(method => method.Name).Order(), names.Order());
        }
        Assert.Equal(expected.Count, actions.Length);
        Assert.All(expected, method => Assert.Single(actions, action => action.MethodInfo == method));
        Assert.Contains("Nexus.Iam.Users.IUserAppService", definition);
        foreach (var type in new[]
        {
            "Applications.CreateApplicationInput", "Applications.UpdateApplicationInput", "Applications.ApplicationSummaryDto",
            "Registration.CreateClientInput", "Registration.UpdateClientInput", "Registration.ClientSummaryDto",
            "Roles.CreateRoleInput", "Roles.UpdateRoleInput", "Roles.RoleSummaryDto",
            "Users.CreateUserInput", "Users.UpdateUserInput", "Users.UserSummaryDto"
        })
            Assert.Contains("Nexus.Iam." + type, definition);
        Assert.DoesNotContain("Nexus.Iam.Authentication.LoginApplicationDto", definition);
        Assert.DoesNotContain(nameof(IamDbContext), definition);
    }

    [Fact]
    public Task Remote_interfaces_resolve_from_the_container_and_are_implemented_by_controllers() =>
        ModuleFixture.RunAsync<NexusIamIntegrationTestsModule>(services =>
        {
            foreach (var contract in typeof(IUserAppService).Assembly.GetTypes()
                         .Where(t => t.IsInterface && typeof(IApplicationService).IsAssignableFrom(t)))
            {
                Assert.NotNull(services.GetRequiredService(contract));
                if (contract.GetCustomAttribute<Volo.Abp.RemoteServiceAttribute>()?.IsEnabled == false)
                {
                    Assert.DoesNotContain(typeof(UserController).Assembly.GetExportedTypes(), contract.IsAssignableFrom);
                    continue;
                }
                var controller = Assert.Single(typeof(UserController).Assembly.GetExportedTypes(),
                    type => type.IsSubclassOf(typeof(ControllerBase)) && contract.IsAssignableFrom(type));
                Assert.Contains(Assert.Single(controller.GetConstructors()).GetParameters(),
                    p => p.ParameterType == contract);
            }
            return Task.CompletedTask;
        });
}
