using System.Reflection;
using System.Xml.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.EntityFrameworkCore;
using Nexus.Iam.HttpApi.Users;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.Permissions;
using Nexus.Iam.TestBase.Fixtures;
using Nexus.Iam.Users;
using Volo.Abp.Application.Services;
using Volo.Abp.Modularity;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Architecture;

public class ArchitectureTests
{
    public ArchitectureTests()
    {
    }

    private static readonly Dictionary<string, string[]> Allowed = new Dictionary<string, string[]>()
    {
        ["Domain.Shared"] = Array.Empty<string>(),
        ["Domain"] = new string[] { "Domain.Shared" },
        ["Application.Contracts"] = new string[] { "Domain.Shared" },
        ["Application"] = new string[] { "Domain", "Application.Contracts" },
        ["EntityFrameworkCore"] = new string[] { "Domain" },
        ["HttpApi"] = new string[] { "Application.Contracts" }
    };

    private static DirectoryInfo SolutionDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "Nexus.slnx")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        return directory;
    }

    [Fact]
    public void Projects_group_sources_by_responsibility_and_keep_service_resolution_at_the_boundary()
    {
        var directory = SolutionDirectory();
        var solution = XDocument.Load(Path.Combine(directory.FullName, "Nexus.slnx"));
        foreach (var project in solution.Descendants("Project"))
        {
            var path = project.Attribute("Path")!.Value;
            var folder = new DirectoryInfo(Path.GetDirectoryName(Path.Combine(directory.FullName, path))!);
            var module = folder.Name.Replace(".", "") + "Module.cs";
            Assert.True(File.Exists(Path.Combine(folder.FullName, module)), path);
            Assert.All(folder.GetFiles("*.cs"), file => Assert.True(
                file.Name == module || file.Name == "Program.cs", file.FullName));

            foreach (var file in folder.EnumerateFiles("*.cs", SearchOption.AllDirectories))
            {
                var segments = Path.GetRelativePath(folder.FullName, file.FullName).Split(Path.DirectorySeparatorChar);
                if (segments[0] is "bin" or "obj" or "Migrations") continue;
                var sourceText = File.ReadAllText(file.FullName);
                Assert.DoesNotMatch(@"\b(?:class|struct|record)\s+\w+(?:<[^>]+>)?\s*\(", sourceText);
                Assert.DoesNotMatch(@"\{\s*get\s*;", sourceText);
            }

            if (path.Contains("/test/", StringComparison.Ordinal)) continue;
            foreach (var subdirectory in folder.GetDirectories().Where(d => d.Name is not ("obj" or "bin")))
            foreach (var source in subdirectory.GetFiles("*.cs", SearchOption.AllDirectories))
            {
                var code = File.ReadAllText(source.FullName);
                Assert.DoesNotMatch(@"\b(RequestServices|LazyServiceProvider|IServiceProvider|GetRequiredService|GetService|FromServices)\b", code);
            }
        }
    }

    [Fact]
    public void Contracts_publish_the_builtin_permission_names_and_definition_provider()
    {
        var contracts = typeof(IUserAppService).Assembly;
        Assert.Same(contracts, typeof(IamPermissions).Assembly);
        Assert.Equal(["IAM.Access", "File.Access", "IAM.Users", "IAM.Roles", "IAM.Applications",
            "IAM.Clients", "IAM.Sessions", "IAM.Audit", "File.Workbench"], IamPermissions.Names);
        Assert.Single(contracts.GetExportedTypes(), type =>
            type.Namespace == "Nexus.Iam.Permissions" &&
            type.IsSubclassOf(typeof(Volo.Abp.Authorization.Permissions.PermissionDefinitionProvider)));
    }

    [Fact]
    public void Layer_references_and_module_dependencies_match()
    {
        var directory = SolutionDirectory();
        var root = Path.Combine(directory.FullName, "modules", "iam", "src");
        foreach (var (layer, dependencies) in Allowed)
        {
            var name = "Nexus.Iam." + layer;
            var project = XDocument.Load(Path.Combine(root, name, name + ".csproj"));
            var references = project.Descendants("ProjectReference")
                .Select(x => Path.GetFileNameWithoutExtension(x.Attribute("Include")!.Value));
            var assembly = Assembly.Load(name);
            var module = Assert.Single(assembly.GetExportedTypes(), t => t.IsSubclassOf(typeof(AbpModule)));
            var dependsOn = module.GetCustomAttributes<DependsOnAttribute>()
                .SelectMany(a => a.GetDependedTypes()).Select(t => t.Assembly.GetName().Name!)
                .Where(n => n.StartsWith("Nexus.", StringComparison.Ordinal));
            var expected = dependencies.Select(d => "Nexus.Iam." + d).Order().ToArray();
            Assert.Equal(expected, references.Order());
            Assert.Equal(expected, dependsOn.Order());
            if (layer != "EntityFrameworkCore")
                Assert.DoesNotContain(assembly.GetReferencedAssemblies(), a =>
                    a.Name!.Contains("EntityFrameworkCore") || a.Name.StartsWith("Npgsql"));
        }
    }

    [Fact]
    public async Task Api_description_exposes_the_Iam_contracts_for_client_generation()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var api = fixture.Api();
        var definition = await api.GetStringAsync("/api/abp/api-definition?includeTypes=true");
        foreach (var contract in typeof(IUserAppService).Assembly.GetTypes()
                     .Where(t => t.IsInterface && typeof(IApplicationService).IsAssignableFrom(t)))
        {
            if (contract.GetCustomAttribute<Volo.Abp.RemoteServiceAttribute>()?.IsEnabled == false)
                Assert.DoesNotContain(contract.FullName!, definition);
            else
                Assert.Contains(contract.FullName!, definition);
        }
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
